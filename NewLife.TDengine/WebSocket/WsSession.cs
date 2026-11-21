using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;

namespace NewLife.TDengine.WebSocket;

/// <summary>WebSocket 会话</summary>
/// <remarks>
/// 支持 taosAdapter 的两个 WebSocket 入口：
/// <c>/ws</c>（默认，原生二进制协议：二进制查询帧 + 取块帧自带完成标志）与 <c>/rest/ws</c>（JSON 请求 + 二进制块）。
/// 两者都用 conn/query/fetch/free_result 一组动作；<c>/ws</c> 不可用时自动回退 <c>/rest/ws</c>。
/// </remarks>
public sealed class WsSession : ITdSession
{
    /// <summary>fetch_block 二进制响应前缀长度：8 字节耗时 + 8 字节结果编号</summary>
    private const Int32 BlockHeaderSize = 16;

    /// <summary>/ws 取块响应的固定头部长度（不含 Message 与 RawBlock）</summary>
    private const Int32 NativeFetchHeaderSize = 51;

    /// <summary>/ws 二进制查询动作</summary>
    private const UInt64 NativeBinaryQuery = 6;

    /// <summary>/ws 取原始块动作</summary>
    private const UInt64 NativeFetchRawBlock = 7;

    /// <summary>/ws STMT2 绑定动作</summary>
    private const UInt64 NativeStmt2Bind = 9;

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
    private Boolean _native;
    private String _database;

    /// <summary>连接模式</summary>
    public TdConnectionMode Mode => TdConnectionMode.WebSocket;

    /// <summary>是否可放回连接池复用</summary>
    /// <remarks>连接已断或释放后不可复用；改过会话状态（切换数据库、执行 USE）的会话由连接层直接释放</remarks>
    public Boolean CanPool => _opened && !_disposed && !_dirty && _client.State == WebSocketState.Open;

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
            _dirty = true;
        }
    }

    /// <summary>服务端版本</summary>
    public String ServerVersion { get; private set; } = String.Empty;

    private Boolean _databaseChanged;
    private Boolean _dirty;

    /// <summary>实例化</summary>
    /// <param name="builder">连接字符串构造器</param>
    public WsSession(TDengineConnectionStringBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        var endpoint = builder.EndPoint;
        Server = endpoint.Server;
        _database = builder.Database;
        _timeZone = ResolveTimeZone(builder.Timezone);
        _native = !String.Equals(builder.WsProtocol, "rest", StringComparison.OrdinalIgnoreCase);
        _client = CreateClient();
    }

    private ClientWebSocket CreateClient()
    {
        var client = new ClientWebSocket();
        client.Options.KeepAliveInterval = TimeSpan.FromSeconds(30);
#if NET6_0_OR_GREATER
        // 传输压缩：permessage-deflate，需要服务端 taosAdapter 开启压缩
        if (_builder.UseCompression) client.Options.DangerousDeflateOptions = new System.Net.WebSockets.WebSocketDeflateOptions();
#endif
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
                ResetClient();
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (_builder.Timeout > 0) cts.CancelAfter(TimeSpan.FromSeconds(_builder.Timeout));

            try
            {
                try
                {
                    await ConnectCoreAsync(cts.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (_native && !cts.IsCancellationRequested && ex is WebSocketException)
                {
                    // 老版本 taosAdapter 没有 /ws 入口（404），回退到 /rest/ws
                    _native = false;
                    ResetClient();
                    await ConnectCoreAsync(cts.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                throw new TDengineException($"无法连接 WebSocket {_builder.EndPoint.Server}，请确认 taosAdapter 已启动且端口可达", ex);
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
            if (!response.Version.IsNullOrEmpty()) ServerVersion = response.Version!;

            _opened = true;
            _databaseChanged = false;
        }
        finally
        {
            _openLock.Release();
        }
    }

    /// <summary>连接 /ws 或 /rest/ws</summary>
    private async Task ConnectCoreAsync(CancellationToken cancellationToken)
    {
        var uri = _builder.EndPoint.GetWebSocketUri(_native ? "/ws" : "/rest/ws");
        await _client.ConnectAsync(uri, cancellationToken).ConfigureAwait(false);
    }

    private void ResetClient()
    {
        _receiveCts?.Cancel();
        try { _client.Abort(); } catch { }
        try { _client.Dispose(); } catch { }
        _client = CreateClient();
    }

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (sql.IsNullOrWhiteSpace()) throw new ArgumentException("SQL 语句不能为空", nameof(sql));
        if (!_opened || _client.State != WebSocketState.Open) await OpenAsync(cancellationToken).ConfigureAwait(false);

        // 用户自己切库后，会话状态与连接字符串不再一致，不再放回池
        if (IsUseStatement(sql)) _dirty = true;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_builder.CommandTimeout > 0) cts.CancelAfter(TimeSpan.FromSeconds(_builder.CommandTimeout));

        // 一个命令只注册一次取消：取消时唤醒所有在途响应等待，消息级等待不再各自注册
        using var cancelRegistration = cts.Token.Register(() => FailAll(new TDengineException(
            cancellationToken.IsCancellationRequested ? "WebSocket 命令已取消" : $"WebSocket 命令超时（{_builder.CommandTimeout} 秒）",
            _client.State != WebSocketState.Open)));

        await _executeLock.WaitAsync(cts.Token).ConfigureAwait(false);
        try
        {
            if (_databaseChanged && !_database.IsNullOrEmpty())
            {
                await ExecuteInternalAsync($"USE `{EscapeIdentifier(_database)}`", CancellationToken.None).ConfigureAwait(false);
                _databaseChanged = false;
            }

            return await ExecuteInternalAsync(sql, CancellationToken.None).ConfigureAwait(false);
        }
        catch (TDengineException ex) when (ex.IsTransient)
        {
            // 连接级故障：标记需要重连，交由连接层重试
            if (_client.State != WebSocketState.Open) _opened = false;
            throw;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 连接已断时按连接级故障上报，让上层自动重连；否则就是真的执行超时
            var broken = _client.State != WebSocketState.Open;
            if (broken) _opened = false;

            throw new TDengineException($"WebSocket 命令超时（{_builder.CommandTimeout} 秒）", broken);
        }
        finally
        {
            _executeLock.Release();
        }
    }

    /// <summary>STMT2 初始化，返回语句编号</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    internal async Task<UInt64> Stmt2InitAsync(CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var json = "{\"action\":\"stmt2_init\",\"args\":{\"req_id\":" + reqId.ToString(CultureInfo.InvariantCulture) +
                   ",\"single_stb_insert\":true,\"single_table_bind_once\":true}}";
        var response = await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
        if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "STMT2 初始化失败");

        return response.StmtId;
    }

    /// <summary>STMT2 预编译，返回列元数据</summary>
    /// <param name="stmtId">语句编号</param>
    /// <param name="sql">SQL</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    internal async Task<WsResponse> Stmt2PrepareAsync(UInt64 stmtId, String sql, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var builder = new StringBuilder(128 + sql.Length);
        builder.Append("{\"action\":\"stmt2_prepare\",\"args\":{\"req_id\":").Append(reqId.ToString(CultureInfo.InvariantCulture))
               .Append(",\"stmt_id\":").Append(stmtId.ToString(CultureInfo.InvariantCulture))
               .Append(",\"get_fields\":true,\"sql\":");
        TdJson.AppendString(builder, sql);
        builder.Append("}}");

        var response = await SendAndWaitAsync(Encoding.UTF8.GetBytes(builder.ToString()), WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
        if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "STMT2 预编译失败");

        return response;
    }

    /// <summary>STMT2 绑定参数块</summary>
    /// <param name="stmtId">语句编号</param>
    /// <param name="block">参数块</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    internal async Task Stmt2BindAsync(UInt64 stmtId, Byte[] block, CancellationToken cancellationToken)
    {
        // 帧头：req_id(8) stmt_id(8) action=9(8) version(2) col_index=-1(4)
        var reqId = NextReqId();
        var frame = new Byte[30 + block.Length];
        TdBinary.WriteUInt64LE(frame, 0, reqId);
        TdBinary.WriteUInt64LE(frame, 8, stmtId);
        TdBinary.WriteUInt64LE(frame, 16, NativeStmt2Bind);
        TdBinary.WriteUInt16LE(frame, 24, 1);
        TdBinary.WriteInt32LE(frame, 26, -1);
        Buffer.BlockCopy(block, 0, frame, 30, block.Length);

        var response = await SendAndWaitAsync(frame, WebSocketMessageType.Binary, reqId, cancellationToken).ConfigureAwait(false);
        if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "STMT2 绑定失败");
    }

    /// <summary>STMT2 执行，返回影响行数</summary>
    /// <param name="stmtId">语句编号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    internal async Task<Int64> Stmt2ExecAsync(UInt64 stmtId, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var json = "{\"action\":\"stmt2_exec\",\"args\":{\"req_id\":" + reqId.ToString(CultureInfo.InvariantCulture) +
                   ",\"stmt_id\":" + stmtId.ToString(CultureInfo.InvariantCulture) + "}}";
        var response = await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
        if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "STMT2 执行失败");

        return response.AffectedRows;
    }

    /// <summary>STMT2 关闭语句</summary>
    /// <param name="stmtId">语句编号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    internal async Task Stmt2CloseAsync(UInt64 stmtId, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var json = "{\"action\":\"stmt2_close\",\"args\":{\"req_id\":" + reqId.ToString(CultureInfo.InvariantCulture) +
                   ",\"stmt_id\":" + stmtId.ToString(CultureInfo.InvariantCulture) + "}}";
        try
        {
            await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // 关闭失败不影响上层
        }
    }

    /// <summary>Schemaless 写入（行协议 / Telnet / JSON）</summary>
    /// <param name="data">待写入数据。行协议每行一条记录</param>
    /// <param name="protocol">写入协议</param>
    /// <param name="precision">时间戳精度</param>
    /// <param name="ttl">数据过期时间，0 表示不过期</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task ExecuteSchemalessAsync(String data, TdSchemalessProtocol protocol, TdSchemalessPrecision precision, Int32 ttl, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (data.IsNullOrEmpty()) throw new ArgumentException("Schemaless 数据不能为空", nameof(data));
        if (!_opened || _client.State != WebSocketState.Open) await OpenAsync(cancellationToken).ConfigureAwait(false);

        await _executeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_databaseChanged && !_database.IsNullOrEmpty())
            {
                await ExecuteInternalAsync($"USE `{EscapeIdentifier(_database)}`", cancellationToken).ConfigureAwait(false);
                _databaseChanged = false;
            }

            var reqId = NextReqId();

            // 报文直接编码进池化缓冲，省掉 StringBuilder→字符串→字节数组两次大拷贝
            var buffer = ArrayPool<Byte>.Shared.Rent(256 + data.Length * 6);
            try
            {
                var pos = 0;
                pos += WriteAscii(buffer, pos, "{\"action\":\"insert\",\"args\":{\"req_id\":");
                pos += WriteAscii(buffer, pos, reqId.ToString(CultureInfo.InvariantCulture));
                pos += WriteAscii(buffer, pos, ",\"protocol\":");
                pos += WriteAscii(buffer, pos, ((Int32)protocol).ToString(CultureInfo.InvariantCulture));
                pos += WriteAscii(buffer, pos, ",\"precision\":\"");
                pos += WriteAscii(buffer, pos, GetPrecisionText(precision));
                pos += WriteAscii(buffer, pos, "\",\"ttl\":");
                pos += WriteAscii(buffer, pos, ttl.ToString(CultureInfo.InvariantCulture));
                pos += WriteAscii(buffer, pos, ",\"data\":\"");
                pos = WriteJsonEscaped(buffer, pos, data);
                pos += WriteAscii(buffer, pos, "\"}}");

                var response = await SendAndWaitAsync(buffer, 0, pos, WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
                if (response.Code != 0) throw new TDengineException(response.Code, response.Message ?? "Schemaless 写入失败");
            }
            finally
            {
                ArrayPool<Byte>.Shared.Return(buffer);
            }
        }
        finally
        {
            _executeLock.Release();
        }
    }

    /// <summary>把 ASCII 文本写入字节缓冲，返回写入长度</summary>
    private static Int32 WriteAscii(Byte[] buffer, Int32 offset, String text) => Encoding.UTF8.GetBytes(text, 0, text.Length, buffer, offset);

    /// <summary>按 JSON 字符串规则写入并转义，返回结束位置</summary>
    /// <remarks>只转义引号、反斜杠与控制字符，其余字符按 UTF-8 原样写入（合法 JSON，且无需二次转码）</remarks>
    private static Int32 WriteJsonEscaped(Byte[] buffer, Int32 offset, String value)
    {
        var pos = offset;
        var start = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch >= ' ' && ch != '"' && ch != '\\') continue;

            if (i > start) pos += Encoding.UTF8.GetBytes(value, start, i - start, buffer, pos);

            switch (ch)
            {
                case '"': buffer[pos++] = (Byte)'\\'; buffer[pos++] = (Byte)'"'; break;
                case '\\': buffer[pos++] = (Byte)'\\'; buffer[pos++] = (Byte)'\\'; break;
                case '\n': buffer[pos++] = (Byte)'\\'; buffer[pos++] = (Byte)'n'; break;
                case '\r': buffer[pos++] = (Byte)'\\'; buffer[pos++] = (Byte)'r'; break;
                case '\t': buffer[pos++] = (Byte)'\\'; buffer[pos++] = (Byte)'t'; break;
                default:
                    buffer[pos++] = (Byte)'\\';
                    buffer[pos++] = (Byte)'u';
                    buffer[pos++] = (Byte)'0';
                    buffer[pos++] = (Byte)'0';
                    buffer[pos++] = HexChar((ch >> 4) & 0xF);
                    buffer[pos++] = HexChar(ch & 0xF);
                    break;
            }
            start = i + 1;
        }

        if (start < value.Length) pos += Encoding.UTF8.GetBytes(value, start, value.Length - start, buffer, pos);

        return pos;
    }

    private static Byte HexChar(Int32 value) => (Byte)(value < 10 ? '0' + value : 'a' + value - 10);

    private static String GetPrecisionText(TdSchemalessPrecision precision) => precision switch
    {
        TdSchemalessPrecision.MicroSecond => "us",
        TdSchemalessPrecision.NanoSecond => "ns",
        _ => "ms",
    };

    private async Task<TdResult> ExecuteInternalAsync(String sql, CancellationToken cancellationToken)
    {
        var query = await QueryAsync(sql, cancellationToken).ConfigureAwait(false);
        if (query.IsUpdate) return TdResult.FromAffected(query.AffectedRows);
        if (query.ResultId == 0 || query.Columns.Length == 0) return new TdResult { AffectedRows = query.AffectedRows };

        // 先把所有二进制块收齐，交给行数据源按需解码
        var blocks = new List<(Byte[] Data, Int32 Offset)>();
        var drained = false;
        try
        {
            while (true)
            {
                Byte[]? data;
                Int32 offset;
                var finished = false;
                if (_native)
                {
                    // /ws：取块响应自带完成标志，无需额外的 JSON fetch
                    var fetch = await FetchNativeAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                    finished = fetch.Finished;
                    data = fetch.Data;
                    offset = fetch.Offset;
                }
                else
                {
                    var fetch = await FetchAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                    if (fetch.Completed)
                    {
                        drained = true;
                        break;
                    }

                    var block = await FetchBlockAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
                    if (block == null) break;

                    data = block;
                    offset = BlockHeaderSize;
                }

                // 完成标志可能与最后一块同帧返回，先收下块再结束
                if (data != null)
                {
                    var rows = WsBlockReader.PeekRows(data, offset);
                    if (rows <= 0) break;

                    blocks.Add((data, offset));
                }

                if (data == null || finished)
                {
                    drained = finished;
                    break;
                }
            }
        }
        finally
        {
            // 结果被取完时服务端已自动释放，不必再发一次 free_result，省掉一条报文
            if (!drained) await FreeResultAsync(query.ResultId, cancellationToken).ConfigureAwait(false);
        }

        // 按需解码：把块交给行数据源，读取器逐行取值时才解码，避免预先构造整份行数组
        return TdResult.FromSource(query.Columns, new WsRowSource(blocks, query.Columns, query.Precision, _timeZone));
    }

    private async Task<WsQueryResult> QueryAsync(String sql, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        WsResponse response;
        if (_native)
        {
            // /ws：二进制查询帧，响应仍是 JSON（含列元数据与结果编号）
            var (frame, frameLength) = BuildNativeQueryFrame(reqId, sql);
            try
            {
                response = await SendAndWaitAsync(frame, 0, frameLength, WebSocketMessageType.Binary, reqId, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                ArrayPool<Byte>.Shared.Return(frame);
            }
        }
        else
        {
            // /rest/ws：JSON 查询报文，直接拼装避免 SQL 先写进临时字符串再复制一次
            var builder = new StringBuilder(48 + sql.Length + 16);
            builder.Append("{\"action\":\"query\",\"args\":{\"req_id\":").Append(reqId.ToString(CultureInfo.InvariantCulture)).Append(",\"sql\":");
            TdJson.AppendString(builder, sql);
            builder.Append("}}");

            var json = builder.ToString();
            response = await SendAndWaitAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text, reqId, cancellationToken).ConfigureAwait(false);
        }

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

    /// <summary>取一块原生二进制结果</summary>
    /// <remarks>
    /// /ws 的取块响应布局（小端）：Flag(8) Action(8) Version(2) Time(8) ReqID(8) Code(4) MessageLen(4)
    /// Message(n) ResultID(8) Finished(1) [RawBlockLength(4) RawBlock]。Finished 为真时消息到 51+n 结束。
    /// </remarks>
    private async Task<NativeFetch> FetchNativeAsync(UInt64 resultId, CancellationToken cancellationToken)
    {
        var reqId = NextReqId();
        var frame = BuildNativeFetchFrame(reqId, resultId);
        var data = await SendAndWaitBinaryAsync(frame, WebSocketMessageType.Binary, cancellationToken).ConfigureAwait(false);

        if (data.Length < NativeFetchHeaderSize) throw new TDengineException($"WebSocket 取块响应长度不足：{data.Length}");

        var version = BitConverter.ToUInt16(data, 16);
        if (version != 1) throw new TDengineException($"不支持的 WebSocket 取块响应版本 {version}");

        var code = BitConverter.ToInt32(data, 34);
        var messageLength = BitConverter.ToInt32(data, 38);
        if (messageLength < 0 || 51 + messageLength > data.Length) throw new TDengineException("WebSocket 取块响应头部长度非法");

        if (code != 0)
        {
            var message = messageLength > 0 ? Encoding.UTF8.GetString(data, 42, messageLength) : String.Empty;
            throw new TDengineException(code, message.IsNullOrEmpty() ? "WebSocket fetch 失败" : message);
        }

        // 完成标志与块可能同帧返回，先解析块再决定是否结束
        var finished = data[50 + messageLength] != 0;

        var offset = 55 + messageLength;
        if (offset + 4 > data.Length) return new NativeFetch { Finished = finished };

        var blockLength = BitConverter.ToInt32(data, 51 + messageLength);
        if (blockLength <= 0 || offset + blockLength > data.Length) return new NativeFetch { Finished = finished };

        return new NativeFetch { Data = data, Offset = offset, Finished = finished };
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

    private Task SendAsync(Byte[] data, WebSocketMessageType messageType, CancellationToken cancellationToken) =>
        SendAsync(data, 0, data.Length, messageType, cancellationToken);

    private async Task SendAsync(Byte[] data, Int32 offset, Int32 count, WebSocketMessageType messageType, CancellationToken cancellationToken)
    {
        if (_client.State != WebSocketState.Open) throw new TDengineException("WebSocket 连接已关闭", true);

        var timeout = _builder.WriteTimeout;
        if (timeout <= 0)
        {
            await _client.SendAsync(new ArraySegment<Byte>(data, offset, count), messageType, true, cancellationToken).ConfigureAwait(false);
            return;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(timeout));
        try
        {
            await _client.SendAsync(new ArraySegment<Byte>(data, offset, count), messageType, true, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TDengineException($"WebSocket 发送超时（{timeout} 秒）", true);
        }
    }

    private Task<WsResponse> SendAndWaitAsync(Byte[] data, UInt64 reqId, CancellationToken cancellationToken) =>
        SendAndWaitAsync(data, WebSocketMessageType.Text, reqId, cancellationToken);

    /// <summary>发送请求并等待响应</summary>
    private Task<WsResponse> SendAndWaitAsync(Byte[] data, WebSocketMessageType messageType, UInt64 reqId, CancellationToken cancellationToken) =>
        SendAndWaitAsync(data, 0, data.Length, messageType, reqId, cancellationToken);

    /// <summary>发送指定区间的请求并等待响应。请求缓冲可用池化数组，发送完成即可归还</summary>
    private async Task<WsResponse> SendAndWaitAsync(Byte[] data, Int32 offset, Int32 count, WebSocketMessageType messageType, UInt64 reqId, CancellationToken cancellationToken)
    {
        var tcs = CreateCompletionSource<WsResponse>();
        _pending[reqId] = tcs;

        var timeout = _builder.ReadTimeout;
        using var timeoutCts = timeout > 0 ? new CancellationTokenSource(TimeSpan.FromSeconds(timeout)) : null;
        using var registration = cancellationToken.CanBeCanceled ? cancellationToken.Register(() =>
        {
            _pending.TryRemove(reqId, out _);
            tcs.TrySetCanceled();
        }) : default;
        using var timeoutRegistration = timeoutCts != null ? timeoutCts.Token.Register(() =>
        {
            _pending.TryRemove(reqId, out _);
            tcs.TrySetException(new TDengineException($"WebSocket 读取超时（{timeout} 秒）", true));
        }) : default;

        // 发送与等待并行：不再为 socket 写单独 yield 一次，发送失败时同步唤醒等待
        ObserveSend(SendAsync(data, offset, count, messageType, cancellationToken), tcs);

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

    /// <summary>监听发送任务，失败时把异常转给等待方</summary>
    /// <remarks>
    /// 发送与响应等待可以并行：响应不可能早于发送完成，故省掉一次 await 就是省掉一次线程池调度。
    /// 续延用 <see cref="TaskContinuationOptions.ExecuteSynchronously"/> 就地执行，同样不多一次调度。
    /// </remarks>
    private static void ObserveSend<T>(Task sendTask, TaskCompletionSource<T> tcs)
    {
        if (sendTask.Status == TaskStatus.RanToCompletion) return;

        _ = sendTask.ContinueWith(static (task, state) =>
        {
            var source = (TaskCompletionSource<T>)state!;
            source.TrySetException(task.Exception!.InnerException ?? task.Exception);
        }, tcs, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>拼装 /ws 二进制查询帧：req_id(8) message_id(8) action(8) version(2) sql_len(4) sql</summary>
    /// <remarks>缓冲从 ArrayPool 租用，发送完成后由调用方归还；大批量写入时 SQL 文本可达数十 KB</remarks>
    private static (Byte[] Buffer, Int32 Length) BuildNativeQueryFrame(UInt64 reqId, String sql)
    {
        var sqlLength = Encoding.UTF8.GetByteCount(sql);
        var total = 30 + sqlLength;
        var frame = ArrayPool<Byte>.Shared.Rent(total);
        TdBinary.WriteUInt64LE(frame, 0, reqId);
        TdBinary.WriteUInt64LE(frame, 8, 0);
        TdBinary.WriteUInt64LE(frame, 16, NativeBinaryQuery);
        TdBinary.WriteUInt16LE(frame, 24, 1);
        TdBinary.WriteInt32LE(frame, 26, sqlLength);
        Encoding.UTF8.GetBytes(sql, 0, sql.Length, frame, 30);

        return (frame, total);
    }

    /// <summary>拼装 /ws 取块帧：req_id(8) result_id(8) action(8) version(8)</summary>
    private static Byte[] BuildNativeFetchFrame(UInt64 reqId, UInt64 resultId)
    {
        var frame = new Byte[32];
        TdBinary.WriteUInt64LE(frame, 0, reqId);
        TdBinary.WriteUInt64LE(frame, 8, resultId);
        TdBinary.WriteUInt64LE(frame, 16, NativeFetchRawBlock);
        TdBinary.WriteUInt64LE(frame, 24, 1);

        return frame;
    }

    /// <summary>发送请求并等待下一条二进制响应</summary>
    /// <remarks>fetch_block 的二进制响应不含 req_id，只能按发送顺序匹配；查询在 <see cref="_executeLock"/> 内串行执行，故同一时刻最多一个等待者。</remarks>
    private Task<Byte[]> SendAndWaitBinaryAsync(Byte[] data, CancellationToken cancellationToken) =>
        SendAndWaitBinaryAsync(data, WebSocketMessageType.Text, cancellationToken);

    /// <summary>发送请求并等待下一条二进制响应</summary>
    /// <param name="data">请求内容</param>
    /// <param name="messageType">消息类型。/rest/ws 用文本帧，/ws 取块用二进制帧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    private async Task<Byte[]> SendAndWaitBinaryAsync(Byte[] data, WebSocketMessageType messageType, CancellationToken cancellationToken)
    {
        var tcs = CreateCompletionSource<Byte[]>();
        _binaryPending = tcs;

        using var registration = cancellationToken.CanBeCanceled ? cancellationToken.Register(() =>
        {
            if (_binaryPending == tcs) _binaryPending = null;
            tcs.TrySetCanceled();
        }) : default;

        ObserveSend(SendAsync(data, messageType, cancellationToken), tcs);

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
                    if (result.MessageType == WebSocketMessageType.Close) throw new TDengineException("WebSocket 收到关闭帧", true);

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

    /// <summary>是否为切换数据库语句</summary>
    /// <param name="sql">SQL 语句</param>
    /// <returns></returns>
    private static Boolean IsUseStatement(String sql)
    {
        var text = sql.TrimStart();
        if (text.Length < 4 || text[3] != ' ') return text.StartsWith("USE`t", StringComparison.OrdinalIgnoreCase);

        return text.StartsWith("USE ", StringComparison.OrdinalIgnoreCase);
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

    /// <summary>/ws 取块结果</summary>
    private sealed class NativeFetch
    {
        /// <summary>结果已取完</summary>
        public Boolean Finished { get; set; }

        /// <summary>消息缓冲，raw block 位于 <see cref="Offset"/></summary>
        public Byte[]? Data { get; set; }

        /// <summary>raw block 在缓冲中的偏移</summary>
        public Int32 Offset { get; set; }
    }
}
