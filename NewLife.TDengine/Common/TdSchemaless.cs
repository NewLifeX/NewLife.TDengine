namespace NewLife.TDengine;

/// <summary>Schemaless 写入协议</summary>
public enum TdSchemalessProtocol
{
    /// <summary>行协议（InfluxDB line protocol）</summary>
    Line = 1,

    /// <summary>Telnet 协议</summary>
    Telnet = 2,

    /// <summary>JSON 协议</summary>
    Json = 3,
}

/// <summary>Schemaless 时间戳精度</summary>
public enum TdSchemalessPrecision
{
    /// <summary>毫秒</summary>
    MilliSecond = 0,

    /// <summary>微秒</summary>
    MicroSecond = 1,

    /// <summary>纳秒</summary>
    NanoSecond = 2,
}