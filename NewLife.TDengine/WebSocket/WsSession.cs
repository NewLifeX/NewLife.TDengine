using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;

namespace NewLife.TDengine.WebSocket;

/// <summary>WebSocket 会话</summary>
/// <remarks>
/// 通过 taosAdapter 的 <c>/rest/ws</c> 接口执行 SQL。连接与普通查询使用 JSON 消息，
/// 查询结果使用二进制 Query + FetchRawBlock 拉取，避免 JSON 逐行序列化。
/// </remarks>
public sealed class WsSession : ITdSession
{
    private readonly TDengineConnectionStringBuilder _builder;
    private readonly TimeZoneInfo _timeZone;
    private readonly SemaphoreSlim _openLock = new(1, 1);
    private readonly SemaphoreSlim _executeLock = new(1, 1);
    private readonly ConcurrentDictionary<UInt64, TaskCompletionSource<WsResponse>> _pending = new();

    private ClientWebSocket _client;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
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
                var block = await FetchBlockAsync(query.ResultId, query.Columns, query.Precision, cancellationToken).ConfigureAwait(false);
                if (block.Reader != null) rows.AddRange(block.Reader.ReadAll());
                if (block.Finished) break;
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
        var request = BuildQueryRequest(sql);
        var reqId = ReadUInt64(request, 0);
        var response = await SendAndWaitAsync(request, WebSocketMessageType.Binary, reqId, cancellationToken).ConfigureAwait(false);
        if (response.Text == null) throw new TDengineException("WebSocket 查询未返回 JSON 响应");

        var dic = JsonParser.Decode(response.Text) ?? throw new TDengineException("无法解析 WebSocket 查询响应");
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

    private async Task<(WsBlockReader? Reader, Boolean Finished)> FetchBlockAsync(UInt64 resultId, TdColumn[] columns, Int32 precision, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var request = new Byte[32];
        WriteUInt64(request, 0, reqId);
        WriteUInt64(request, 8, resultId);
        WriteUInt64(request, 16, 7);
        WriteUInt64(request, 24, 1);

        var response = await SendAndWaitAsync(request, WebSocketMessageType.Binary, reqId, cancellationToken).ConfigureAwait(false);
        var data = response.Binary ?? throw new TDengineException("WebSocket 取块未返回二进制响应");
        if (data.Length < 55) throw new TDengineException("WebSocket 取块响应长度不足");

        var version = ReadUInt16(data, 16);
        if (version != 1) throw new TDengineException($"不支持的 WebSocket 取块协议版本 {version}");

        var code = (Int32)ReadUInt32(data, 34);
        var messageLength = (Int32)ReadUInt32(data, 38);
        var message = messageLength > 0 ? Encoding.UTF8.GetString(data, 42, messageLength) : String.Empty;
        if (code != 0) throw new TDengineException(code, message);

        var finished = data[50 + messageLength] != 0;
        if (finished) return (null, true);

        var rawLength = (Int32)ReadUInt32(data, 51 + messageLength);
        var blockOffset = 55 + messageLength;
        if (rawLength <= 0 || blockOffset + rawLength > data.Length) return (null, true);

        var block = new Byte[rawLength];
        Buffer.BlockCopy(data, blockOffset, block, 0, rawLength);

        return (new WsBlockReader(block, columns, precision, _timeZone), false);
    }

    private async Task FreeResultAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        if (resultId == 0) return;

        try
        {
            await SendJsonAsync("free_result", new Dictionary<String, Object?> { ["id"] = (Int64)resultId }, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // 释放失败不影响结果
        }
    }

    private Byte[] BuildQueryRequest(String sql)
    {
        var bytes = Encoding.UTF8.GetBytes(sql);
        var request = new Byte[30 + bytes.Length];
        WriteUInt64(request, 0, NextReqId());
        WriteUInt64(request, 8, 0);
        WriteUInt64(request, 16, 6);
        WriteUInt16(request, 24, 1);
        WriteUInt32(request, 26, (UInt32)bytes.Length);
        Buffer.BlockCopy(bytes, 0, request, 30, bytes.Length);
        return request;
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
        var response = await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
        if (response.Text == null) throw new TDengineException($"WebSocket {action} 未返回 JSON 响应");

        return JsonParser.Decode(response.Text) ?? throw new TDengineException($"无法解析 WebSocket {action} 响应");
    }

    private async Task SendAsync(Byte[] data, WebSocketMessageType messageType, CancellationToken cancellationToken)
    {
        if (_client.State != WebSocketState.Open) throw new TDengineException("WebSocket 连接已关闭");

        await _client.SendAsync(new ArraySegment<Byte>(data), messageType, true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WsResponse> SendAndWaitAsync(Byte[] data, WebSocketMessageType messageType, UInt64 reqId, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<WsResponse>();
        _pending[reqId] = tcs;

        using var registration = cancellationToken.Register(() =>
        {
            _pending.TryRemove(reqId, out _);
            tcs.TrySetCanceled();
        });

        await SendAsync(data, messageType, cancellationToken).ConfigureAwait(false);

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
                    if (data.Length < 16) continue;

                    var flag = ReadUInt64(data, 0);
                    var reqId = flag == UInt64.MaxValue ? ReadUInt64(data, 26) : ReadUInt64(data, 8);
                    Complete(reqId, new WsResponse { Binary = data });
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    var dic = JsonParser.Decode(Encoding.UTF8.GetString(data));
                    if (dic != null)
                    {
                        var reqId = GetUInt64(dic, "req_id");
                        if (reqId > 0) Complete(reqId, new WsResponse { Text = Encoding.UTF8.GetString(data) });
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

    private void Complete(UInt64 reqId, WsResponse response)
    {
        if (_pending.TryRemove(reqId, out var tcs)) tcs.TrySetResult(response);
    }

    private void FailAll(Exception ex)
    {
        foreach (var item in _pending)
        {
            item.Value.TrySetException(ex);
        }
        _pending.Clear();
    }

    private UInt64 NextReqId() => (UInt64)Interlocked.Increment(ref _reqId);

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

    private static void WriteUInt16(Byte[] buffer, Int32 offset, UInt16 value)
    {
        buffer[offset] = (Byte)value;
        buffer[offset + 1] = (Byte)(value >> 8);
    }

    private static void WriteUInt32(Byte[] buffer, Int32 offset, UInt32 value)
    {
        for (var i = 0; i < 4; i++) buffer[offset + i] = (Byte)(value >> (8 * i));
    }

    private static void WriteUInt64(Byte[] buffer, Int32 offset, UInt64 value)
    {
        for (var i = 0; i < 8; i++) buffer[offset + i] = (Byte)(value >> (8 * i));
    }

    private static UInt16 ReadUInt16(Byte[] buffer, Int32 offset) => (UInt16)(buffer[offset] | (buffer[offset + 1] << 8));

    private static UInt32 ReadUInt32(Byte[] buffer, Int32 offset) => (UInt32)(buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24));

    private static UInt64 ReadUInt64(Byte[] buffer, Int32 offset)
    {
        var value = 0UL;
        for (var i = 7; i >= 0; i--) value = (value << 8) | buffer[offset + i];
        return value;
    }

    private sealed class WsResponse
    {
        public Byte[]? Binary { get; set; }
        public String? Text { get; set; }
    }

    private sealed class WsQueryResult
    {
        public Boolean IsUpdate { get; set; }
        public Int64 AffectedRows { get; set; }
        public UInt64 ResultId { get; set; }
        public Int32 Precision { get; set; }
        public TdColumn[] Columns { get; set; } = [];
    }
}
