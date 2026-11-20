namespace NewLife.TDengine;

/// <summary>TDengine 连接模式</summary>
public enum TdConnectionMode
{
    /// <summary>自动识别。根据连接串中的 URI scheme 决定</summary>
    Auto = 0,

    /// <summary>HTTP REST。经由 taosAdapter，默认端口 6041</summary>
    Rest = 1,

    /// <summary>WebSocket。经由 taosAdapter，默认端口 6041，支持二进制结果块</summary>
    WebSocket = 2,

    /// <summary>原生 RPC。直连 taosd，默认端口 6030，仅兼容 TDengine 2.x</summary>
    Rpc = 3,
}
