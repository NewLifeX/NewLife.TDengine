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
    /// <summary>fetch_block 二进制响应前缀长度：8 字节耗时 + 8 字节结果编号</summary>
    private const Int32 BlockHeaderSize = 16;

    private readonly TDengineConnectionStringBuilder _builder;
    private readonly TimeZoneInfo _timeZone;
    private readonly SemaphoreSlim _openLock = new(1, 1);
    private readonly SemaphoreSlim _executeLock = new(1, 1);
    private readonly ConcurrentDictionary<UInt64, TaskCompletionSource<WsResponse>> _pending = new();

    private ClientWebSocket _client;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
    private TaskCompletionSource<Byte[]>? _binaryPending;
    private Byte[] _receiveBuffer = new Byte[8192];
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

            var args = new StringBuilder(128);
            args.Append("\"user\":");
            TdJson.AppendString(args, _builder.Username);
            args.Append(",\"password\":");
            TdJson.AppendString(args, _builder.Password);
            args.Append(",\"db\":");
            TdJson.AppendString(args, _database);
            args.Append(",\"tz\":");
            TdJson.AppendString(args, _builder.Timezone);
            args.Append(",\"app\":");
            TdJson.AppendString(args, _builder.ApplicationName);
            args.Append(",\"connector\":\"newlife-tdengine\"");
            if (!_builder.Token.IsNullOrWhiteSpace())
            {
                args.Append(",\"bearer_token\":");
                TdJson.AppendString(args, _builder.Token);
            }

            var response = await SendJsonAsync("conn", args.ToString(), cts.Token).ConfigureAwait(false);
            if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "WebSocket 连接失败");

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

        // 先把所有二进制块收齐，按块头行数一次性分配结果数组，避免 List 扩容与 ToArray 复制
        var blocks = new List<Byte[]>();
        var count = 0;
        try
        {
            while (true)
            {
                var fetch = await FetchAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                if (fetch.Completed) break;

                var block = await FetchBlockAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                if (block == null || block.Length <= BlockHeaderSize) break;

                var rows = WsBlockReader.PeekRows(block, BlockHeaderSize);
                if (rows <= 0) break;

                count += rows;
                blocks.Add(block);
            }
        }
        finally
        {
            await FreeResultAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
        }

        var all = new Object?[count][];
        var offset = 0;
        foreach (var block in blocks)
        {
            var reader = new WsBlockReader(block, BlockHeaderSize, block.Length, query.Columns, query.Precision, _timeZone);
            offset += reader.ReadAll(all, offset);
        }

        return new TdResult
        {
            Columns = query.Columns,
            Rows = all,
        };
    }

    private async Task<WsQueryResult> QueryAsync(String sql, CancellationToken cancellationToken)
    {
        // 直接拼装报文，避免 SQL 先写进临时字符串再复制一次
        var reqId = NextReqId();
        var builder = new StringBuilder(48 + sql.Length + 16);
        builder.Append("{\"action\":\"query\",\"args\":{\"req_id\":").Append(reqId.ToString(CultureInfo.InvariantCulture)).Append(",\"sql\":");
        TdJson.AppendString(builder, sql);
        builder.Append("}}");

        var json = builder.ToString();
        var response = await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), reqId, cancellationToken).ConfigureAwait(false);
        if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "WebSocket 查询失败");

        var result = new WsQueryResult
        {
            IsUpdate = response.IsUpdate,
            AffectedRows = response.AffectedRows,
            ResultId = response.Id,
            Precision = response.Precision,
        };

        var names = response.Names;
        var count = names?.Count ?? 0;
        if (count > 0 && !result.IsUpdate)
        {
            var types = response.Types;
            var lengths = response.Lengths;
            var precisions = response.Precisions;
            var scales = response.Scales;

            var columns = new TdColumn[count];
            for (var i = 0; i < count; i++)
            {
                var type = TdDataTypeHelper.FromCode(GetAt(types, i));
                var column = new TdColumn
                {
                    Name = names![i] ?? String.Empty,
                    DataType = type,
                    Length = GetAt(lengths, i),
                    Precision = (Byte)GetAt(precisions, i),
                    Scale = (Byte)GetAt(scales, i),
                };
                columns[i] = column;
            }
            result.Columns = columns;
        }

        return result;
    }

    private async Task<WsFetchResult> FetchAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        var response = await SendJsonAsync("fetch", "\"id\":" + resultId.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "WebSocket fetch 失败");

        return new WsFetchResult
        {
            Completed = response.Completed,
            Rows = response.Rows,
        };
    }

    /// <summary>取一块二进制结果</summary>
    /// <remarks>返回值包含前 16 字节的耗时与结果编号前缀，由 <see cref="WsBlockReader"/> 按偏移解析，避免整块复制一次。</remarks>
    private async Task<Byte[]?> FetchBlockAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var json = BuildMessage("fetch_block", "\"id\":" + resultId.ToString(CultureInfo.InvariantCulture), reqId);
        var data = await SendAndWaitBinaryAsync(Encoding.UTF8.GetBytes(json), cancellationToken).ConfigureAwait(false);

        return data.Length <= BlockHeaderSize ? null : data;
    }

    private async Task FreeResultAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        if (resultId == 0) return;

        // 服务端在 fetch 返回 completed 后已自动释放结果，此时 free_result 不会回包；
        // 这里只发不等，避免为不存在的编号空等超时。
        try
        {
            var json = BuildMessage("free_result", "\"id\":" + resultId.ToString(CultureInfo.InvariantCulture), NextReqId());
            await SendAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // 释放失败不影响结果
        }
    }

    private async Task<WsResponse> SendJsonAsync(String action, String args, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var json = BuildMessage(action, args, reqId);

        return await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), reqId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>拼装 <c>{"action":...,"args":{"req_id":...,...}}</c> 报文</summary>
    private static String BuildMessage(String action, String args, UInt64 reqId)
    {
        var builder = new StringBuilder(48 + args.Length);
        builder.Append("{\"action\":\"").Append(action).Append("\",\"args\":{\"req_id\":").Append(reqId.ToString(CultureInfo.InvariantCulture));
        if (!args.IsNullOrEmpty()) builder.Append(',').Append(args);
        builder.Append("}}");

        return builder.ToString();
    }

    private static Int32 GetAt(List<Int32>? values, Int32 index) => values != null && index < values.Count ? values[index] : 0;

    private async Task SendAsync(Byte[] data, WebSocketMessageType messageType, CancellationToken cancellationToken)
    {
        if (_client.State != WebSocketState.Open) throw new TDengineException("WebSocket 连接已关闭");

        await _client.SendAsync(new ArraySegment<Byte>(data), messageType, true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WsResponse> SendAndWaitAsync(Byte[] data, UInt64 reqId, CancellationToken cancellationToken)
    {
        var tcs = CreateCompletionSource<WsResponse>();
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
        var buffer = _receiveBuffer;
        try
        {
            while (_client.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                var length = 0;
                WebSocketReceiveResult result;
                do
                {
                    if (length == buffer.Length)
                    {
                        Array.Resize(ref buffer, buffer.Length * 2);
                        _receiveBuffer = buffer;
                    }

                    result = await _client.ReceiveAsync(new ArraySegment<Byte>(buffer, length, buffer.Length - length), cancellationToken).ConfigureAwait(false);
                    if (result.MessageType == WebSocketMessageType.Close) throw new TDengineException("WebSocket 收到关闭帧");

                    length += result.Count;
                } while (!result.EndOfMessage);

                // 二进制消息需要独立数组保留到结果集组装；文本消息直接在复用缓冲上解析，避免复制与字符串分配
                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    var data = new Byte[length];
                    if (length > 0) Buffer.BlockCopy(buffer, 0, data, 0, length);

                    var binary = _binaryPending;
                    if (binary != null) SetResult(binary, data);
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    if (WsResponse.TryParse(buffer, 0, length, out var response) && response.ReqId > 0 && _pending.TryRemove(response.ReqId, out var tcs))
                        SetResult(tcs, response);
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
