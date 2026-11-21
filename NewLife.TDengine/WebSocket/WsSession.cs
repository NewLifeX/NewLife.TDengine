using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;

namespace NewLife.TDengine.WebSocket;

/// <summary>WebSocket 会话</summary>
/// <remarks>
/// 通过 taosAdapter 的 <c>/rest/ws</c> 接口执行 SQL：conn/query/fetch/fetch_block/free_result 全部使用
/// JSON 请求与响应，fetch_block 的响应为“16 字节前缀 + raw block”的二进制消息，避免逐行 JSON 序列化。
/// </remarks>
public sealed class WsSession : ITdSession
{
    private readonly TDengineConnectionStringBuilder _builder;
    private readonly TimeZoneInfo _timeZone;
    private readonly SemaphoreSlim _openLock = new(1, 1);
    private readonly SemaphoreSlim _executeLock = new(1, 1);
    private readonly ConcurrentDictionary<UInt64, TaskCompletionSource<String>> _pending = new();

    private ClientWebSocket _client;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
    private TaskCompletionSource<Byte[]>? _binaryPending;
    private Int64 _reqId = DateTime.Now.Ticks;
    private Boolean _opened;
    private Boolean _disposed;
    private String _database;

    /// <summary>连接模式</summary>
    public TdConnectionMode Mode => TdConnectionMode.WebSocket;

    /// <summary>服务端地址</summary>
    public String Server { get; }

    /// <summary>数据库</summary>
    public String Database
    {
        get => _database;
        set
        {
            if (_database == value) return;

            _database = value ?? String.Empty;
            _databaseChanged = true;
        }
    }

    /// <summary>服务端版本</summary>
    public String ServerVersion { get; private set; } = String.Empty;

    private Boolean _databaseChanged;

    /// <summary>实例化</summary>
    /// <param name="builder">连接字符串构造器</param>
    public WsSession(TDengineConnectionStringBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        var endpoint = builder.EndPoint;
        Server = endpoint.Server;
        _database = builder.Database;
        _timeZone = ResolveTimeZone(builder.Timezone);
        _client = CreateClient();
    }

    private ClientWebSocket CreateClient()
    {
        var client = new ClientWebSocket();
        client.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
        return client;
    }

    /// <summary>打开连接</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_opened && _client.State == WebSocketState.Open) return;

        await _openLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_opened && _client.State == WebSocketState.Open) return;

            if (_client.State != WebSocketState.None)
            {
                _receiveCts?.Cancel();
                try { _client.Abort(); } catch { }
                _client.Dispose();
                _client = CreateClient();
            }

            var uri = _builder.EndPoint.WebSocketUri;
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_builder.Timeout > 0) cts.CancelAfter(TimeSpan.FromSeconds(_builder.Timeout));

            try
            {
                await _client.ConnectAsync(uri, cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                throw new TDengineException($"无法连接 WebSocket {uri}，请确认 taosAdapter 已启动且端口可达", ex);
            }

            _receiveCts = new CancellationTokenSource();
            _receiveTask = Task.Run(() => ReceiveLoopAsync(_receiveCts.Token));

            var args = new Dictionary<String, Object?>
            {
                ["user"] = _builder.Username,
                ["password"] = _builder.Password,
                ["db"] = _database,
                ["tz"] = _builder.Timezone,
                ["app"] = _builder.ApplicationName,
                ["connector"] = "newlife-tdengine",
            };
            if (!_builder.Token.IsNullOrWhiteSpace()) args["bearer_token"] = _builder.Token;

            var response = await SendJsonAsync("conn", args, cts.Token).ConfigureAwait(false);
            var code = GetInt32(response, "code");
            if (code != 0) throw new TDengineException(code, GetString(response, "message") ?? "WebSocket 连接失败");

            _opened = true;
            _databaseChanged = false;
        }
        finally
        {
            _openLock.Release();
        }
    }

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (sql.IsNullOrWhiteSpace()) throw new ArgumentException("SQL 语句不能为空", nameof(sql));
        if (!_opened) await OpenAsync(cancellationToken).ConfigureAwait(false);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_builder.CommandTimeout > 0) cts.CancelAfter(TimeSpan.FromSeconds(_builder.CommandTimeout));

        await _executeLock.WaitAsync(cts.Token).ConfigureAwait(false);
        try
        {
            if (_databaseChanged && !_database.IsNullOrEmpty())
            {
                await ExecuteInternalAsync($"USE `{EscapeIdentifier(_database)}`", cts.Token).ConfigureAwait(false);
                _databaseChanged = false;
            }

            return await ExecuteInternalAsync(sql, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TDengineException($"WebSocket 命令超时（{_builder.CommandTimeout} 秒）");
        }
        finally
        {
            _executeLock.Release();
        }
    }

    private async Task<TdResult> ExecuteInternalAsync(String sql, CancellationToken cancellationToken)
    {
        var query = await QueryAsync(sql, cancellationToken).ConfigureAwait(false);
        if (query.IsUpdate) return TdResult.FromAffected(query.AffectedRows);
        if (query.ResultId == 0 || query.Columns.Length == 0) return new TdResult { AffectedRows = query.AffectedRows };

        var rows = new List<Object?[]>();
        try
        {
            while (true)
            {
                var fetch = await FetchAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                if (fetch.Completed) break;

                var block = await FetchBlockAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                if (block == null || block.Length == 0) break;

                var reader = new WsBlockReader(block, query.Columns, query.Precision, _timeZone);
                rows.AddRange(reader.ReadAll());
            }
        }
        finally
        {
            await FreeResultAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
        }

        return new TdResult
        {
            Columns = query.Columns,
            Rows = rows.ToArray(),
        };
    }

    private async Task<WsQueryResult> QueryAsync(String sql, CancellationToken cancellationToken)
    {
        var dic = await SendJsonAsync("query", new Dictionary<String, Object?> { ["sql"] = sql }, cancellationToken).ConfigureAwait(false);
        var code = GetInt32(dic, "code");
        if (code != 0) throw new TDengineException(code, GetString(dic, "message") ?? "WebSocket 查询失败");

        var result = new WsQueryResult
        {
            IsUpdate = GetBoolean(dic, "is_update"),
            AffectedRows = GetInt64(dic, "affected_rows"),
            ResultId = GetUInt64(dic, "id"),
            Precision = GetInt32(dic, "precision"),
        };

        var count = GetInt32(dic, "fields_count");
        if (count > 0 && !result.IsUpdate)
        {
            var names = GetList(dic, "fields_names");
            var types = GetList(dic, "fields_types");
            var lengths = GetList(dic, "fields_lengths");
            var precisions = GetList(dic, "fields_precisions");
            var scales = GetList(dic, "fields_scales");

            var columns = new TdColumn[count];
            for (var i = 0; i < count; i++)
            {
                var type = TdDataTypeHelper.FromCode(i < types.Count ? ToInt32(types[i]) : 0);
                var column = new TdColumn
                {
                    Name = i < names.Count ? names[i] + "" : String.Empty,
                    DataType = type,
                    Length = i < lengths.Count ? ToInt32(lengths[i]) : 0,
                    Precision = i < precisions.Count ? (Byte)ToInt32(precisions[i]) : (Byte)0,
                    Scale = i < scales.Count ? (Byte)ToInt32(scales[i]) : (Byte)0,
                };
                columns[i] = column;
            }
            result.Columns = columns;
        }

        return result;
    }

    private async Task<WsFetchResult> FetchAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        var dic = await SendJsonAsync("fetch", new Dictionary<String, Object?> { ["id"] = (Int64)resultId }, cancellationToken).ConfigureAwait(false);
        var code = GetInt32(dic, "code");
        if (code != 0) throw new TDengineException(code, GetString(dic, "message") ?? "WebSocket fetch 失败");

        return new WsFetchResult
        {
            Completed = GetBoolean(dic, "completed"),
            Rows = GetInt32(dic, "rows"),
        };
    }

    private async Task<Byte[]?> FetchBlockAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var message = new Dictionary<String, Object?>
        {
            ["action"] = "fetch_block",
            ["args"] = new Dictionary<String, Object?>
            {
                ["req_id"] = (Int64)reqId,
                ["id"] = (Int64)resultId,
            },
        };

        var data = await SendAndWaitBinaryAsync(Encoding.UTF8.GetBytes(message.ToJson()), cancellationToken).ConfigureAwait(false);
        // 二进制响应前 16 字节为耗时与结果编号，随后是 raw block
        if (data.Length <= 16) return null;

        var block = new Byte[data.Length - 16];
        Buffer.BlockCopy(data, 16, block, 0, block.Length);
        return block;
    }

    private async Task FreeResultAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        if (resultId == 0) return;

        // 服务端在 fetch 返回 completed 后已自动释放结果，此时 free_result 不会回包；
        // 这里只发不等，避免为不存在的编号空等超时。
        try
        {
            var message = new Dictionary<String, Object?>
            {
                ["action"] = "free_result",
                ["args"] = new Dictionary<String, Object?>
                {
                    ["req_id"] = (Int64)NextReqId(),
                    ["id"] = (Int64)resultId,
                },
            };
            await SendAsync(Encoding.UTF8.GetBytes(message.ToJson()), WebSocketMessageType.Text, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // 释放失败不影响结果
        }
    }

    private async Task<IDictionary<String, Object?>> SendJsonAsync(String action, IDictionary<String, Object?> args, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        args["req_id"] = (Int64)reqId;

        var message = new Dictionary<String, Object?>
        {
            ["action"] = action,
            ["args"] = args,
        };
        var json = message.ToJson();
        var text = await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), reqId, cancellationToken).ConfigureAwait(false);

        return JsonParser.Decode(text) ?? throw new TDengineException($"无法解析 WebSocket {action} 响应");
    }

    private async Task SendAsync(Byte[] data, WebSocketMessageType messageType, CancellationToken cancellationToken)
    {
        if (_client.State != WebSocketState.Open) throw new TDengineException("WebSocket 连接已关闭");

        await _client.SendAsync(new ArraySegment<Byte>(data), messageType, true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<String> SendAndWaitAsync(Byte[] data, UInt64 reqId, CancellationToken cancellationToken)
    {
        var tcs = CreateCompletionSource<String>();
        _pending[reqId] = tcs;

        using var registration = cancellationToken.Register(() =>
        {
            _pending.TryRemove(reqId, out _);
            tcs.TrySetCanceled();
        });

        await SendAsync(data, WebSocketMessageType.Text, cancellationToken).ConfigureAwait(false);

        try
        {
            return await tcs.Task.ConfigureAwait(false);
        }
        catch
        {
            _pending.TryRemove(reqId, out _);
            throw;
        }
    }

    /// <summary>发送请求并等待下一条二进制响应</summary>
    /// <remarks>fetch_block 的二进制响应不含 req_id，只能按发送顺序匹配；查询在 <see cref="_executeLock"/> 内串行执行，故同一时刻最多一个等待者。</remarks>
    private async Task<Byte[]> SendAndWaitBinaryAsync(Byte[] data, CancellationToken cancellationToken)
    {
        var tcs = CreateCompletionSource<Byte[]>();
        _binaryPending = tcs;

        using var registration = cancellationToken.Register(() =>
        {
            if (_binaryPending == tcs) _binaryPending = null;
            tcs.TrySetCanceled();
        });

        await SendAsync(data, WebSocketMessageType.Text, cancellationToken).ConfigureAwait(false);

        try
        {
            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            if (_binaryPending == tcs) _binaryPending = null;
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new Byte[8192];
        try
        {
            while (_client.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                using var stream = new MemoryStream();
                WebSocketReceiveResult result;
                do
                {
                    result = await _client.ReceiveAsync(new ArraySegment<Byte>(buffer), cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) throw new TDengineException("WebSocket 收到关闭帧");

                    stream.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);

                var data = stream.ToArray();
                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    var binary = _binaryPending;
                    if (binary != null) SetResult(binary, data);
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    var text = Encoding.UTF8.GetString(data);
                    var dic = JsonParser.Decode(text);
                    if (dic != null)
                    {
                        var reqId = GetUInt64(dic, "req_id");
                        if (reqId > 0 && _pending.TryRemove(reqId, out var tcs)) SetResult(tcs, text);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            FailAll(ex);
            _opened = false;
        }
    }

    private void FailAll(Exception ex)
    {
        foreach (var item in _pending)
        {
            item.Value.TrySetException(ex);
        }
        _pending.Clear();

        var binary = _binaryPending;
        _binaryPending = null;
        binary?.TrySetException(ex);
    }

    private UInt64 NextReqId() => (UInt64)Interlocked.Increment(ref _reqId);

    /// <summary>创建响应等待源</summary>
    /// <remarks>续延必须脱离接收循环线程执行，否则调用方同步等待（如 <c>DbDataAdapter.Fill</c>）会阻塞接收循环，把接收循环自己堵死。</remarks>
    private static TaskCompletionSource<T> CreateCompletionSource<T>() =>
#if NET45
        new TaskCompletionSource<T>();
#else
        new(TaskCreationOptions.RunContinuationsAsynchronously);
#endif

    /// <summary>设置响应结果</summary>
    private static void SetResult<T>(TaskCompletionSource<T> tcs, T value)
    {
#if NET45
        // net45 没有 RunContinuationsAsynchronously，改由线程池完成，效果等价
        ThreadPool.QueueUserWorkItem(_ => tcs.TrySetResult(value));
#else
        tcs.TrySetResult(value);
#endif
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WsSession));
    }

    /// <summary>关闭连接</summary>
    public void Close()
    {
        if (_disposed) return;

        _disposed = true;
        _opened = false;
        try { _receiveCts?.Cancel(); } catch { }
        try { _client.Abort(); } catch { }
        try { _client.Dispose(); } catch { }
        FailAll(new ObjectDisposedException(nameof(WsSession)));
    }

    /// <summary>销毁</summary>
    public void Dispose() => Close();

    private static TimeZoneInfo ResolveTimeZone(String id)
    {
        if (id.IsNullOrWhiteSpace()) return TimeZoneInfo.Local;

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch
        {
            return TimeZoneInfo.Local;
        }
    }

    private static String EscapeIdentifier(String name) => name.Replace("`", "``");

    private static IList<Object> GetList(IDictionary<String, Object?> dic, String key) => dic.TryGetValue(key, out var value) && value is IList<Object> list ? list : new List<Object>();

    private static Int32 GetInt32(IDictionary<String, Object?> dic, String key) => dic.TryGetValue(key, out var value) && value != null ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : 0;

    private static Int64 GetInt64(IDictionary<String, Object?> dic, String key) => dic.TryGetValue(key, out var value) && value != null ? Convert.ToInt64(value, CultureInfo.InvariantCulture) : 0;

    private static UInt64 GetUInt64(IDictionary<String, Object?> dic, String key) => dic.TryGetValue(key, out var value) && value != null ? Convert.ToUInt64(value, CultureInfo.InvariantCulture) : 0;

    private static Boolean GetBoolean(IDictionary<String, Object?> dic, String key) => dic.TryGetValue(key, out var value) && value != null && Convert.ToBoolean(value, CultureInfo.InvariantCulture);

    private static String? GetString(IDictionary<String, Object?> dic, String key) => dic.TryGetValue(key, out var value) ? value + "" : null;

    private static Int32 ToInt32(Object? value) => value == null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    private sealed class WsQueryResult
    {
        public Boolean IsUpdate { get; set; }
        public Int64 AffectedRows { get; set; }
        public UInt64 ResultId { get; set; }
        public Int32 Precision { get; set; }
        public TdColumn[] Columns { get; set; } = [];
    }

    private sealed class WsFetchResult
    {
        public Boolean Completed { get; set; }
        public Int32 Rows { get; set; }
    }
}
