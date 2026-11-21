namespace NewLife.TDengine;

/// <summary>结果行数据源</summary>
/// <remarks>
/// 让 <see cref="TdResult"/> 可以“不物化”地按行列取值：WebSocket 直接解码二进制块，
/// 只有真正访问 <see cref="TdResult.Rows"/> 时才整体物化。数据读取器走这里可以省掉整份行数组。
/// </remarks>
internal interface ITdRowSource
{
    /// <summary>行数</summary>
    Int32 RowCount { get; }

    /// <summary>读取单元格。空值返回 <see langword="null"/></summary>
    /// <param name="row">行号</param>
    /// <param name="column">列号</param>
    /// <returns></returns>
    Object? GetValue(Int32 row, Int32 column);

    /// <summary>整体物化为行数组</summary>
    /// <returns></returns>
    Object?[][] Materialize();
}

/// <summary>按行数组读取的数据源</summary>
internal sealed class ArrayRowSource : ITdRowSource
{
    private readonly Object?[][] _rows;

    public ArrayRowSource(Object?[][] rows) => _rows = rows ?? [];

    public Int32 RowCount => _rows.Length;

    public Object? GetValue(Int32 row, Int32 column) => _rows[row][column];

    public Object?[][] Materialize() => _rows;
}
