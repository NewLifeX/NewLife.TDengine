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

    /// <summary>连接模式</summary>
    public TdConnectionMode Mode
    {
        get
        {
            var protocol = GetString("Protocol", String.Empty);
            if (!protocol.IsNullOrWhiteSpace()) return ParseProtocol(protocol);
            return TdEndpoint.Parse(GetServerWithSsl()).Mode;
        }
    }

    /// <summary>解析后的服务端地址</summary>
    public TdEndpoint EndPoint => TdEndpoint.Parse(GetServerWithSsl(), Mode, Port);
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