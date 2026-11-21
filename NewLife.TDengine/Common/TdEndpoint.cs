namespace NewLife.TDengine;

/// <summary>TDengine 服务端地址</summary>
/// <remarks>
/// 负责把 <c>http://</c>、<c>ws://</c>、<c>tcp://</c> 等地址解析为连接模式、主机、端口与基础 URI。
/// </remarks>
public sealed class TdEndpoint
{
    /// <summary>连接模式</summary>
    public TdConnectionMode Mode { get; }

    /// <summary>URI 协议</summary>
    public String Scheme { get; }

    /// <summary>主机</summary>
    public String Host { get; }

    /// <summary>端口</summary>
    public Int32 Port { get; }

    /// <summary>原始服务端地址</summary>
    public String Server { get; }

    /// <summary>解析后的 URI</summary>
    public Uri Uri { get; }

    /// <summary>是否使用 SSL</summary>
    public Boolean UseSsl => Scheme is "https" or "wss";

    /// <summary>主机与端口</summary>
    public String Authority => Uri.Authority;

    /// <summary>REST 基础地址</summary>
    public Uri RestBaseUri
    {
        get
        {
            var builder = new UriBuilder(Uri)
            {
                Path = String.Empty,
                Query = String.Empty,
                Fragment = String.Empty,
            };
            return builder.Uri;
        }
    }

    /// <summary>WebSocket 地址</summary>
    public Uri WebSocketUri => GetWebSocketUri("/rest/ws");

    /// <summary>取指定路径的 WebSocket 地址</summary>
    /// <param name="path">接口路径，例如 <c>/rest/ws</c> 或 <c>/ws</c></param>
    /// <returns></returns>
    public Uri GetWebSocketUri(String path)
    {
        var builder = new UriBuilder(Uri)
        {
            Scheme = UseSsl ? "wss" : "ws",
            Path = path,
            Query = String.Empty,
            Fragment = String.Empty,
        };
        return builder.Uri;
    }

    private TdEndpoint(TdConnectionMode mode, String scheme, String host, Int32 port, String server, Uri uri)
    {
        Mode = mode;
        Scheme = scheme;
        Host = host;
        Port = port;
        Server = server;
        Uri = uri;
    }

    /// <summary>解析服务端地址</summary>
    /// <param name="server">服务端地址，例如 <c>http://127.0.0.1:6041</c>、<c>ws://127.0.0.1:6041</c> 或 <c>tcp://127.0.0.1:6030</c>。未指定协议时按 <c>tcp://</c> 处理</param>
    /// <param name="mode">指定连接模式。为 <see cref="TdConnectionMode.Auto"/> 时按 URI scheme 推断</param>
    /// <param name="port">指定端口。为 0 时使用地址中的端口或模式默认端口</param>
    /// <returns></returns>
    public static TdEndpoint Parse(String server, TdConnectionMode mode = TdConnectionMode.Auto, Int32 port = 0)
    {
        if (server.IsNullOrWhiteSpace()) throw new ArgumentException("服务端地址不能为空", nameof(server));

        var text = server.Trim();
        if (!text.Contains("://"))
        {
            var defaultScheme = mode switch
            {
                TdConnectionMode.Rest => "http",
                TdConnectionMode.WebSocket => "ws",
                _ => "tcp",
            };
            text = defaultScheme + "://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)) throw new ArgumentException($"无法解析服务端地址：{server}", nameof(server));

        var scheme = uri.Scheme.ToLowerInvariant();
        var inferred = scheme switch
        {
            "http" or "https" => TdConnectionMode.Rest,
            "ws" or "wss" => TdConnectionMode.WebSocket,
            "tcp" or "udp" => TdConnectionMode.Rpc,
            _ => TdConnectionMode.Auto,
        };

        if (mode == TdConnectionMode.Auto) mode = inferred;
        if (mode == TdConnectionMode.Auto) throw new ArgumentException($"不支持的 URI 协议：{scheme}", nameof(server));
        if (inferred != TdConnectionMode.Auto && inferred != mode)
            throw new ArgumentException($"连接串协议 {scheme} 与指定连接模式 {mode} 不一致", nameof(server));

        var defaultPort = mode switch
        {
            TdConnectionMode.Rest => scheme == "https" ? 443 : 6041,
            TdConnectionMode.WebSocket => scheme == "wss" ? 443 : 6041,
            _ => 6030,
        };

        var explicitPort = HasExplicitPort(uri);
        var realPort = port > 0 ? port : explicitPort && uri.Port > 0 ? uri.Port : defaultPort;

        var builder = new UriBuilder(uri) { Port = realPort };
        return new TdEndpoint(mode, scheme, uri.Host, realPort, server, builder.Uri);
    }

    /// <summary>地址中是否显式写了端口</summary>
    /// <param name="uri">URI</param>
    /// <returns></returns>
    public static Boolean HasExplicitPort(Uri uri)
    {
        var authority = uri.Authority;
        var index = authority.LastIndexOf(':');
        if (index < 0) return false;

        var bracket = authority.LastIndexOf(']');
        return index > bracket;
    }

    /// <summary>友好字符串</summary>
    /// <returns></returns>
    public override String ToString() => $"{Mode} {Uri}";
}
