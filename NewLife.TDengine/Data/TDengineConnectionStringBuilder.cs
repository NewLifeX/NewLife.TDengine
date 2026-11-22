using System.Data.Common;
using System.Globalization;

namespace NewLife.TDengine;

/// <summary>TDengine 连接字符串构造器</summary>
/// <remarks>
/// 支持 <c>http://</c>、<c>https://</c>、<c>ws://</c>、<c>wss://</c>、<c>tcp://</c>、<c>udp://</c> 六种地址前缀。
/// 未写前缀时按 <c>tcp://</c> 处理；未写端口时按模式取默认端口。
/// </remarks>
public class TDengineConnectionStringBuilder : DbConnectionStringBuilder
{
    #region 属性
    /// <summary>服务端地址。支持带 URI scheme 的地址</summary>
    public String Server
    {
        get => GetString("Server", "tcp://127.0.0.1:6030");
        set => this["Server"] = value;
    }

    /// <summary>端口。为 0 时使用地址中的端口或模式默认端口</summary>
    public Int32 Port
    {
        get => GetInt32("Port", 0);
        set => this["Port"] = value;
    }

    /// <summary>数据库</summary>
    public String Database
    {
        get => GetString("Database", String.Empty);
        set => this["Database"] = value;
    }

    /// <summary>用户名</summary>
    public String Username
    {
        get => GetString("Username", "root");
        set => this["Username"] = value;
    }

    /// <summary>密码</summary>
    public String Password
    {
        get => GetString("Password", "taosdata");
        set => this["Password"] = value;
    }

    /// <summary>连接超时。单位秒，默认 30</summary>
    public Int32 Timeout
    {
        get => GetInt32("Timeout", 30);
        set => this["Timeout"] = value;
    }

    /// <summary>命令超时。单位秒，默认 30</summary>
    public Int32 CommandTimeout
    {
        get => GetInt32("CommandTimeout", 30);
        set => this["CommandTimeout"] = value;
    }

    /// <summary>读超时。单位秒，0 表示沿用命令超时</summary>
    /// <remarks>WebSocket 每次等待响应、REST 每次等待响应体都受它约束；为 0 时用 <see cref="CommandTimeout"/></remarks>
    public Int32 ReadTimeout
    {
        get => GetInt32("ReadTimeout", 0);
        set => this["ReadTimeout"] = value;
    }

    /// <summary>写超时。单位秒，0 表示沿用命令超时</summary>
    public Int32 WriteTimeout
    {
        get => GetInt32("WriteTimeout", 0);
        set => this["WriteTimeout"] = value;
    }

    /// <summary>是否自动重连。连接级故障后重建连接并重试当前命令，默认开启</summary>
    public Boolean AutoReconnect
    {
        get => GetBoolean("AutoReconnect", true);
        set => this["AutoReconnect"] = value;
    }

    /// <summary>重连 / 故障转移的重试次数，默认 1 次</summary>
    public Int32 ReconnectRetries
    {
        get => GetInt32("ReconnectRetries", 1);
        set => this["ReconnectRetries"] = value;
    }

    /// <summary>重试间隔。单位秒，默认 0</summary>
    public Int32 ReconnectInterval
    {
        get => GetInt32("ReconnectInterval", 0);
        set => this["ReconnectInterval"] = value;
    }

    /// <summary>是否复用连接。关闭后每次打开都重新握手，默认开启</summary>
    /// <remarks>
    /// ADO.NET 的常规用法是每条命令开关一次连接，WebSocket 握手（TCP + 升级 + conn）约 2.6 毫秒，
    /// 比一条点查本身还贵。开启后关闭连接只是归还会话，下次打开直接复用。
    /// </remarks>
    public Boolean Pooling
    {
        get => GetBoolean("Pooling", true);
        set => this["Pooling"] = value;
    }

    /// <summary>空闲会话在池中的最长保留时间（秒），默认 300 秒，0 表示不过期</summary>
    /// <remarks>超时的会话在下次取用时释放，避免长跑进程把服务端连接一直占着</remarks>
    public Int32 PoolIdleTimeout
    {
        get => GetInt32("PoolIdleTimeout", 300);
        set => this["PoolIdleTimeout"] = value;
    }

    /// <summary>是否故障转移。配置多个地址时，连接失败或断线后切换下一个地址，默认开启</summary>
    public Boolean Failover
    {
        get => GetBoolean("Failover", true);
        set => this["Failover"] = value;
    }

    /// <summary>是否启用传输压缩（WebSocket permessage-deflate），默认关闭</summary>
    /// <remarks>需要服务端 taosAdapter 支持；仅 net6.0 及以上生效，低版本会忽略该设置</remarks>
    public Boolean UseCompression
    {
        get => GetBoolean("UseCompression", false);
        set => this["UseCompression"] = value;
    }

    /// <summary>时区。IANA 名称，例如 <c>Asia/Shanghai</c></summary>
    public String Timezone
    {
        get => GetString("Timezone", String.Empty);
        set => this["Timezone"] = value;
    }

    /// <summary>Bearer Token。设置后优先于用户名密码</summary>
    public String Token
    {
        get => GetString("Token", String.Empty);
        set => this["Token"] = value;
    }

    /// <summary>是否使用 SSL。会把 http/ws 地址升级为 https/wss</summary>
    public Boolean UseSsl
    {
        get => GetBoolean("UseSSL", false);
        set => this["UseSSL"] = value;
    }

    /// <summary>应用名</summary>
    public String ApplicationName
    {
        get => GetString("ApplicationName", "NewLife.TDengine");
        set => this["ApplicationName"] = value;
    }

    /// <summary>WebSocket 协议。<c>native</c>（默认）走 /ws 二进制查询，<c>rest</c> 走 /rest/ws JSON 查询</summary>
    /// <remarks>
    /// <c>/ws</c> 是 taosAdapter 的原生二进制协议入口，请求帧为二进制、取块自带完成标志；
    /// 老版本 taosAdapter 没有该入口时，驱动会自动回退到 <c>/rest/ws</c>。
    /// </remarks>
    public String WsProtocol
    {
        get => GetString("WsProtocol", "native");
        set => this["WsProtocol"] = value;
    }

    /// <summary>服务端地址列表。可用逗号或竖线分隔多个地址，实现故障转移</summary>
    public String[] Servers => Server.Split([',', '|'], StringSplitOptions.RemoveEmptyEntries).Select(e => e.Trim()).Where(e => e.Length > 0).ToArray();

    /// <summary>解析后的地址列表</summary>
    public TdEndpoint[] EndPoints
    {
        get
        {
            var servers = Servers;
            if (servers.Length == 0) return [EndPoint];

            var list = new TdEndpoint[servers.Length];
            for (var i = 0; i < servers.Length; i++)
            {
                var server = servers[i];
                if (UseSsl)
                {
                    if (server.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) server = "https://" + server.Substring(7);
                    else if (server.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) server = "wss://" + server.Substring(5);
                }

                list[i] = TdEndpoint.Parse(server, Mode, Port);
            }

            return list;
        }
    }

    /// <summary>连接模式</summary>
    public TdConnectionMode Mode
    {
        get
        {
            var protocol = GetString("Protocol", String.Empty);
            if (!protocol.IsNullOrWhiteSpace()) return ParseProtocol(protocol);
            return TdEndpoint.Parse(GetFirstServer()).Mode;
        }
    }

    /// <summary>解析后的服务端地址。多地址时取第一个</summary>
    public TdEndpoint EndPoint => TdEndpoint.Parse(GetFirstServer(), Mode, Port);
    #endregion

    #region 构造
    /// <summary>实例化</summary>
    public TDengineConnectionStringBuilder() { }

    /// <summary>用连接字符串实例化</summary>
    /// <param name="connectionString">连接字符串。可以只写服务端地址</param>
    public TDengineConnectionStringBuilder(String connectionString)
    {
        if (connectionString.IsNullOrWhiteSpace()) return;

        if (!connectionString.Contains("="))
        {
            Server = connectionString;
            return;
        }

        ConnectionString = connectionString;
        Normalize();
    }
    #endregion

    #region 方法
    private void Normalize()
    {
        Alias("DataSource", "Server");
        Alias("Data Source", "Server");
        Alias("Host", "Server");
        Alias("Address", "Server");
        Alias("Initial Catalog", "Database");
        Alias("Db", "Database");
        Alias("User ID", "Username");
        Alias("User", "Username");
        Alias("Uid", "Username");
        Alias("Pwd", "Password");
        Alias("Mode", "Protocol");
        Alias("Connection Timeout", "Timeout");
        Alias("Connect Timeout", "Timeout");
        Alias("App", "ApplicationName");
    }

    private void Alias(String source, String target)
    {
        if (source.EqualIgnoreCase(target)) return;
        if (!TryGetValue(source, out var value)) return;

        Remove(source);
        if (!ContainsKey(target)) this[target] = value;
    }

    /// <summary>取第一个服务端地址，用于推断连接模式与单地址场景</summary>
    private String GetFirstServer()
    {
        var server = GetServerWithSsl();
        var index = server.IndexOfAny([',', '|']);
        return index > 0 ? server.Substring(0, index).Trim() : server;
    }

    private String GetServerWithSsl()
    {
        var server = Server.Trim();
        if (!UseSsl) return server;

        if (server.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return "https://" + server.Substring(7);
        if (server.StartsWith("ws://", StringComparison.OrdinalIgnoreCase)) return "wss://" + server.Substring(5);
        return server;
    }

    /// <summary>解析协议名</summary>
    /// <param name="protocol">协议名。Rest/Http、WebSocket/Ws、Rpc/Native/Tcp、Auto</param>
    /// <returns></returns>
    public static TdConnectionMode ParseProtocol(String protocol)
    {
        if (protocol.IsNullOrWhiteSpace()) return TdConnectionMode.Auto;

        return protocol.Trim().ToLowerInvariant() switch
        {
            "rest" or "http" or "https" => TdConnectionMode.Rest,
            "websocket" or "ws" or "wss" => TdConnectionMode.WebSocket,
            "rpc" or "native" or "tcp" or "udp" => TdConnectionMode.Rpc,
            "auto" => TdConnectionMode.Auto,
            _ => throw new ArgumentException($"不支持的连接协议：{protocol}", nameof(protocol)),
        };
    }

    private String GetString(String key, String defaultValue)
    {
        if (TryGetValue(key, out var value) && value != null)
        {
            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (!text.IsNullOrWhiteSpace()) return text;
        }
        return defaultValue;
    }

    private Int32 GetInt32(String key, Int32 defaultValue)
    {
        if (TryGetValue(key, out var value) && value != null)
        {
            if (value is Int32 number) return number;
            if (Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result)) return result;
        }
        return defaultValue;
    }

    private Boolean GetBoolean(String key, Boolean defaultValue)
    {
        if (TryGetValue(key, out var value) && value != null)
        {
            if (value is Boolean flag) return flag;
            var text = Convert.ToString(value, CultureInfo.InvariantCulture);
            if (Boolean.TryParse(text, out var result)) return result;
            if (text == "1") return true;
            if (text == "0") return false;
        }
        return defaultValue;
    }
    #endregion
}