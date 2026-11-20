using System.Globalization;

namespace NewLife.TDengine;

/// <summary>TDengine 数据类型</summary>
/// <remarks>
/// 数值与官方 <c>TDengineDataType</c> 保持一致，便于直接解析 WebSocket 二进制块的列类型字节。
/// </remarks>
public enum TdDataType
{
    /// <summary>未知类型</summary>
    Unknown = -1,

    /// <summary>空类型</summary>
    Null = 0,

    /// <summary>布尔</summary>
    Bool = 1,

    /// <summary>8 位有符号整数</summary>
    TinyInt = 2,

    /// <summary>16 位有符号整数</summary>
    SmallInt = 3,

    /// <summary>32 位有符号整数</summary>
    Int = 4,

    /// <summary>64 位有符号整数</summary>
    BigInt = 5,

    /// <summary>单精度浮点</summary>
    Float = 6,

    /// <summary>双精度浮点</summary>
    Double = 7,

    /// <summary>二进制字符串</summary>
    Binary = 8,

    /// <summary>时间戳</summary>
    Timestamp = 9,

    /// <summary>多字节字符串</summary>
    NChar = 10,

    /// <summary>8 位无符号整数</summary>
    UTinyInt = 11,

    /// <summary>16 位无符号整数</summary>
    USmallInt = 12,

    /// <summary>32 位无符号整数</summary>
    UInt = 13,

    /// <summary>64 位无符号整数</summary>
    UBigInt = 14,

    /// <summary>JSON</summary>
    Json = 15,

    /// <summary>变长二进制</summary>
    VarBinary = 16,

    /// <summary>定点小数</summary>
    Decimal = 17,

    /// <summary>二进制大对象</summary>
    Blob = 18,

    /// <summary>中等二进制大对象</summary>
    MediumBlob = 19,

    /// <summary>几何数据</summary>
    Geometry = 20,

    /// <summary>64 位定点小数</summary>
    Decimal64 = 21,
}

/// <summary>数据类型辅助</summary>
public static class TdDataTypeHelper
{
    /// <summary>获取 ADO.NET 对应的 CLR 类型</summary>
    /// <param name="type">数据类型</param>
    /// <returns></returns>
#if NET6_0_OR_GREATER
    [return: System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties)]
#endif
    public static Type ToType(this TdDataType type) => type switch
    {
        TdDataType.Bool => typeof(Boolean),
        TdDataType.TinyInt => typeof(SByte),
        TdDataType.SmallInt => typeof(Int16),
        TdDataType.Int => typeof(Int32),
        TdDataType.BigInt => typeof(Int64),
        TdDataType.Float => typeof(Single),
        TdDataType.Double => typeof(Double),
        TdDataType.Binary => typeof(Byte[]),
        TdDataType.Timestamp => typeof(DateTime),
        TdDataType.NChar => typeof(String),
        TdDataType.UTinyInt => typeof(Byte),
        TdDataType.USmallInt => typeof(UInt16),
        TdDataType.UInt => typeof(UInt32),
        TdDataType.UBigInt => typeof(UInt64),
        TdDataType.Json => typeof(Byte[]),
        TdDataType.VarBinary => typeof(Byte[]),
        TdDataType.Decimal => typeof(Decimal),
        TdDataType.Decimal64 => typeof(Decimal),
        TdDataType.Blob => typeof(Byte[]),
        TdDataType.MediumBlob => typeof(Byte[]),
        TdDataType.Geometry => typeof(Byte[]),
        _ => typeof(Object),
    };

    /// <summary>获取 TDengine 类型名</summary>
    /// <param name="type">数据类型</param>
    /// <returns></returns>
    public static String ToTypeName(this TdDataType type) => type switch
    {
        TdDataType.Null => "NULL",
        TdDataType.Bool => "BOOL",
        TdDataType.TinyInt => "TINYINT",
        TdDataType.SmallInt => "SMALLINT",
        TdDataType.Int => "INT",
        TdDataType.BigInt => "BIGINT",
        TdDataType.Float => "FLOAT",
        TdDataType.Double => "DOUBLE",
        TdDataType.Binary => "BINARY",
        TdDataType.Timestamp => "TIMESTAMP",
        TdDataType.NChar => "NCHAR",
        TdDataType.UTinyInt => "TINYINT UNSIGNED",
        TdDataType.USmallInt => "SMALLINT UNSIGNED",
        TdDataType.UInt => "INT UNSIGNED",
        TdDataType.UBigInt => "BIGINT UNSIGNED",
        TdDataType.Json => "JSON",
        TdDataType.VarBinary => "VARBINARY",
        TdDataType.Decimal => "DECIMAL",
        TdDataType.Decimal64 => "DECIMAL",
        TdDataType.Blob => "BLOB",
        TdDataType.MediumBlob => "MEDIUMBLOB",
        TdDataType.Geometry => "GEOMETRY",
        _ => "UNDEFINED",
    };

    /// <summary>是否变长类型</summary>
    /// <param name="type">数据类型</param>
    /// <returns></returns>
    public static Boolean IsVariableLength(this TdDataType type) => type is TdDataType.Binary or TdDataType.NChar or TdDataType.Json or TdDataType.VarBinary or TdDataType.Geometry or TdDataType.Blob or TdDataType.MediumBlob;

    /// <summary>由 TDengine 类型码转换</summary>
    /// <param name="code">类型码</param>
    /// <returns></returns>
    public static TdDataType FromCode(Int32 code)
    {
        var type = (TdDataType)code;
        return Enum.IsDefined(typeof(TdDataType), type) ? type : TdDataType.Unknown;
    }

    /// <summary>由 REST/WS 返回的类型名解析</summary>
    /// <param name="typeName">类型名，例如 <c>TINYINT UNSIGNED</c> 或 <c>DECIMAL(8, 4)</c></param>
    /// <returns></returns>
    public static TdDataType Parse(String? typeName)
    {
        if (typeName.IsNullOrEmpty()) return TdDataType.Unknown;

        var text = typeName.Trim().ToUpperInvariant();
        if (text.StartsWith("DECIMAL", StringComparison.Ordinal)) return TdDataType.Decimal;
        if (text.StartsWith("MEDIUMBLOB", StringComparison.Ordinal)) return TdDataType.MediumBlob;

        return text switch
        {
            "NULL" => TdDataType.Null,
            "BOOL" or "BOOLEAN" => TdDataType.Bool,
            "TINYINT" => TdDataType.TinyInt,
            "TINYINT UNSIGNED" => TdDataType.UTinyInt,
            "SMALLINT" => TdDataType.SmallInt,
            "SMALLINT UNSIGNED" => TdDataType.USmallInt,
            "INT" or "INTEGER" => TdDataType.Int,
            "INT UNSIGNED" or "INTEGER UNSIGNED" => TdDataType.UInt,
            "BIGINT" => TdDataType.BigInt,
            "BIGINT UNSIGNED" => TdDataType.UBigInt,
            "FLOAT" => TdDataType.Float,
            "DOUBLE" => TdDataType.Double,
            "BINARY" or "VARCHAR" => TdDataType.Binary,
            "TIMESTAMP" => TdDataType.Timestamp,
            "NCHAR" => TdDataType.NChar,
            "JSON" => TdDataType.Json,
            "VARBINARY" => TdDataType.VarBinary,
            "BLOB" => TdDataType.Blob,
            "GEOMETRY" => TdDataType.Geometry,
            _ => TdDataType.Unknown,
        };
    }

    /// <summary>解析 DECIMAL(p, s) 中的精度与小数位</summary>
    /// <param name="typeName">类型名</param>
    /// <param name="precision">精度</param>
    /// <param name="scale">小数位</param>
    public static void ParseDecimal(String? typeName, out Byte precision, out Byte scale)
    {
        precision = 0;
        scale = 0;
        if (typeName.IsNullOrEmpty()) return;

        var start = typeName.IndexOf('(');
        var end = typeName.IndexOf(')', start + 1);
        if (start < 0 || end < 0) return;

        var parts = typeName.Substring(start + 1, end - start - 1).Split(',');
        if (parts.Length > 0 && Byte.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var p)) precision = p;
        if (parts.Length > 1 && Byte.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) scale = s;
    }
}
