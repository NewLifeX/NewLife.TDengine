namespace NewLife.TDengine;

/// <summary>TDengine 列元数据</summary>
public sealed class TdColumn
{
    /// <summary>列名</summary>
    public String Name { get; set; } = String.Empty;

    /// <summary>数据类型</summary>
    public TdDataType DataType { get; set; }

    /// <summary>声明长度</summary>
    public Int32 Length { get; set; }

    /// <summary>DECIMAL 精度</summary>
    public Byte Precision { get; set; }

    /// <summary>DECIMAL 小数位</summary>
    public Byte Scale { get; set; }

    /// <summary>类型名</summary>
    public String TypeName => DataType.ToTypeName();

    /// <summary>对应的 CLR 类型</summary>
#if NET6_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties)]
#endif
    public Type ClrType => DataType.ToType();

    /// <summary>创建列</summary>
    /// <param name="name">列名</param>
    /// <param name="type">数据类型</param>
    /// <param name="length">长度</param>
    /// <returns></returns>
    public static TdColumn Create(String name, TdDataType type, Int32 length) => new() { Name = name, DataType = type, Length = length };

    /// <summary>友好字符串</summary>
    /// <returns></returns>
    public override String ToString() => $"{Name} {TypeName}({Length})";
}
