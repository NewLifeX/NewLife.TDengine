namespace NewLife.TDengine;

/// <summary>TDengine 执行结果</summary>
/// <remarks>
/// 统一 REST、WebSocket 与原生 RPC 三种传输的结果模型，ADO.NET 数据读取器只依赖本类型。
/// </remarks>
public sealed class TdResult
{
    private Object?[][]? _rows;

    /// <summary>列元数据</summary>
    public TdColumn[] Columns { get; set; } = [];

    /// <summary>数据行。每行长度等于列数，空值使用 <see langword="null"/></summary>
    /// <remarks>首次访问时才把底层数据源整体物化，只按行取值时不会产生整份行数组</remarks>
    public Object?[][] Rows
    {
        get => _rows ??= Source?.Materialize() ?? [];
        set
        {
            _rows = value ?? [];
            Source = null;
        }
    }

    /// <summary>影响行数</summary>
    public Int64 AffectedRows { get; set; }

    /// <summary>是否为写入语句</summary>
    public Boolean IsUpdate { get; set; }

    /// <summary>按需解码的行数据源。为空时直接使用 <see cref="Rows"/></summary>
    internal ITdRowSource? Source { get; set; }

    /// <summary>字段数</summary>
    public Int32 FieldCount => Columns.Length;

    /// <summary>数据行数</summary>
    public Int32 RowCount => _rows?.Length ?? Source?.RowCount ?? 0;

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

    /// <summary>创建行数据源结果</summary>
    /// <param name="columns">列元数据</param>
    /// <param name="source">按需解码的行数据源</param>
    /// <returns></returns>
    internal static TdResult FromSource(TdColumn[] columns, ITdRowSource source) => new()
    {
        Columns = columns,
        Source = source,
    };

    /// <summary>友好字符串</summary>
    /// <returns></returns>
    public override String ToString() => IsUpdate ? $"Affected={AffectedRows}" : $"Columns={Columns.Length}, Rows={RowCount}";
}
