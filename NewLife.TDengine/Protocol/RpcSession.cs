using System.Diagnostics;
using System.Net.Sockets;
using NewLife.Security;

namespace NewLife.TDengine.Protocol;

/// <summary>原生 RPC 会话（TDengine 2.x）</summary>
/// <remarks>
/// 使用 2.x <c>SRpcHead</c> 协议直连 taosd 6030 端口。当前完成连接握手与服务端版本查询；
/// 完整的 SQL 解析/查询协议尚未实现，TOKEN 3.x 请使用 WebSocket 或 REST 模式。
/// </remarks>
public sealed class RpcSession : ITdSession
{
    private readonly TDengineConnectionStringBuilder _builder;
    private readonly TdEndpoint _endpoint;
    private TcpClient? _tcp;
    private UdpClient? _udp;
    private NetworkStream? _stream;
    private Boolean _connected;
    private Int32 _transId;
    private String _serverVersion = String.Empty;

    /// <summary>连接模式</summary>
    public TdConnectionMode Mode => TdConnectionMode.Rpc;

    /// <summary>服务端地址</summary>
    public String Server => _endpoint.Server;

    /// <summary>数据库</summary>
    public String Database { get; set; }

    /// <summary>服务端版本</summary>
    public String ServerVersion => _serverVersion;

    /// <summary>实例化</summary>
    /// <param name="builder">连接字符串构造器</param>
    public RpcSession(TDengineConnectionStringBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));
        _endpoint = builder.EndPoint;
        Database = builder.Database;
    }

    /// <summary>打开连接</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        if (_connected) return;

        var timeout = _builder.Timeout > 0 ? _builder.Timeout : 30;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(timeout));

        if (_endpoint.Scheme.EqualIgnoreCase("udp"))
        {
            _udp = new UdpClient();
            _udp.Connect(_endpoint.Host, _endpoint.Port);
        }
        else
        {
            _tcp = new TcpClient { NoDelay = true };
            try
            {
                await _tcp.ConnectAsync(_endpoint.Host, _endpoint.Port).ConfigureAwait(false);
                _stream = _tcp.GetStream();
            }
            catch (Exception ex)
            {
                throw new TDengineException($"无法连接原生 RPC {_endpoint.Uri}，请确认 taosd 已启动且 6030 端口可达", ex);
            }
        }

        var message = new ConnectMsg
        {
            ClientVersion = "2.2.0.5",
            MsgVersion = String.Empty,
            Db = Database,
            AppName = _builder.ApplicationName,
            ProcessId = Process.GetCurrentProcess().Id,
        };

        var head = new RpcHead
        {
            Security = 1,
            Type = MsgType.Connect,
            Payload = message.Write(),
            Username = _builder.Username,
            Secret = _builder.Password.MD5(),
            MsgVersion = 0x00020200,
            Ahandle = 2,
            SourceId = 1,
            LinkUid = (UInt32)Guid.NewGuid().GetHashCode(),
            TranscationId = (UInt16)Interlocked.Increment(ref _transId),
            Timestamp = (Int32)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds,
        };

        var response = await SendAndReceiveAsync(head.Write(), cts.Token).ConfigureAwait(false);
        var reply = new RpcHead();
        if (!reply.Read(response)) throw new TDengineException("无法解析原生 RPC 连接响应");
        if (reply.Code != 0) throw new TDengineException(reply.Code, $"原生 RPC 连接失败（{reply.Type}）");

        var connect = new ConnectResponse();
        if (reply.Payload != null) connect.Read(reply.Payload);
        _serverVersion = connect.ServerVersion;

        _connected = true;
    }

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default)
    {
        if (sql.IsNullOrWhiteSpace()) throw new ArgumentException("SQL 语句不能为空", nameof(sql));
        if (!_connected) await OpenAsync(cancellationToken).ConfigureAwait(false);

        var text = sql.Trim().TrimEnd(';');

        if (text.EqualIgnoreCase("SELECT SERVER_VERSION()") || text.EqualIgnoreCase("SELECT SERVER_VERSION() AS SERVER_VERSION"))
        {
            var column = TdColumn.Create("server_version", TdDataType.NChar, 0);
            return new TdResult
            {
                Columns = [column],
                Rows = [new Object?[] { _serverVersion }],
            };
        }

        if (text.StartsWith("USE ", StringComparison.OrdinalIgnoreCase))
        {
            var db = text.Substring(4).Trim().Trim('`');
            Database = db;
            Close();
            await OpenAsync(cancellationToken).ConfigureAwait(false);
            return TdResult.FromAffected(0);
        }

        throw new TDengineException("tcp:// 原生 RPC 2.x 目前仅完成连接握手与服务端版本查询。TDengine 3.x 请使用 ws:// 或 http:// 连接；2.x 的完整 SQL 协议尚未实现");
    }

    private async Task<Byte[]> SendAndReceiveAsync(Byte[] frame, CancellationToken cancellationToken)
    {
        if (_udp != null)
        {
            using var registration = cancellationToken.Register(() => { try { _udp.Close(); } catch { } });
            try
            {
                await _udp.SendAsync(frame, frame.Length).ConfigureAwait(false);
                var received = await _udp.ReceiveAsync().ConfigureAwait(false);
                return received.Buffer;
            }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException)
            {
                throw new TDengineException("原生 RPC UDP 通信失败", ex);
            }
        }

        var stream = _stream ?? throw new TDengineException("原生 RPC 连接未打开");
        await stream.WriteAsync(frame, 0, frame.Length, cancellationToken).ConfigureAwait(false);

        var header = await ReadExactAsync(stream, RpcHead.HeaderSize, cancellationToken).ConfigureAwait(false);
        var length = TdBinary.ReadInt32BE(header, 56);
        if (length < RpcHead.HeaderSize || length > 16 * 1024 * 1024) throw new TDengineException($"原生 RPC 响应长度非法：{length}");

        var rest = length > RpcHead.HeaderSize ? await ReadExactAsync(stream, length - RpcHead.HeaderSize, cancellationToken).ConfigureAwait(false) : new Byte[0];
        var response = new Byte[length];
        Buffer.BlockCopy(header, 0, response, 0, header.Length);
        if (rest.Length > 0) Buffer.BlockCopy(rest, 0, response, header.Length, rest.Length);

        return response;
    }

    private static async Task<Byte[]> ReadExactAsync(NetworkStream stream, Int32 count, CancellationToken cancellationToken)
    {
        var buffer = new Byte[count];
        var offset = 0;
        while (offset < count)
        {
            var n = await stream.ReadAsync(buffer, offset, count - offset, cancellationToken).ConfigureAwait(false);
            if (n <= 0) throw new TDengineException("原生 RPC 连接已关闭");

            offset += n;
        }
        return buffer;
    }

    /// <summary>关闭连接</summary>
    public void Close()
    {
        _connected = false;

        try { _stream?.Dispose(); } catch { }
        try { _tcp?.Close(); } catch { }
        try { _udp?.Close(); } catch { }

        _stream = null;
        _tcp = null;
        _udp = null;
    }

    /// <summary>销毁</summary>
    public void Dispose() => Close();
}

