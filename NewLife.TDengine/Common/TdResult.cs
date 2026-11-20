namespace NewLife.TDengine;

/// <summary>TDengine 执行结果</summary>
/// <remarks>
/// 统一 REST、WebSocket 与原生 RPC 三种传输的结果模型，ADO.NET 数据读取器只依赖本类型。
/// </remarks>
public sealed class TdResult
{
    /// <summary>列元数据</summary>
    public TdColumn[] Columns { get; set; } = [];

    /// <summary>数据行。每行长度等于列数，空值使用 <see langword="null"/></summary>
    public Object?[][] Rows { get; set; } = [];

    /// <summary>影响行数</summary>
    public Int64 AffectedRows { get; set; }

    /// <summary>是否为写入语句</summary>
    public Boolean IsUpdate { get; set; }

    /// <summary>字段数</summary>
    public Int32 FieldCount => Columns.Length;

    /// <summary>数据行数</summary>
    public Int32 RowCount => Rows.Length;

    /// <summary>创建写入结果</summary>
    /// <param name="affectedRows">影响行数</param>
    /// <returns></returns>
    public static TdResult FromAffected(Int64 affectedRows) => new()
    {
        IsUpdate = true,
        AffectedRows = affectedRows,
        Columns = [TdColumn.Create("affected_rows", TdDataType.BigInt, 8)],
        Rows = [[affectedRows]],
    };

    /// <summary>友好字符串</summary>
    /// <returns></returns>
    public override String ToString() => IsUpdate ? $"Affected={AffectedRows}" : $"Columns={Columns.Length}, Rows={Rows.Length}";
}
