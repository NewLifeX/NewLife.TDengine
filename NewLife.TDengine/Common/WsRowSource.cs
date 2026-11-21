using NewLife.TDengine.WebSocket;

namespace NewLife.TDengine;

/// <summary>WebSocket 二进制块数据源</summary>
/// <remarks>
/// 按需解码：读取器逐行取值时直接落到 <see cref="WsBlockReader"/>，不预先构造整份行数组。
/// 只有调用 <see cref="Materialize"/> 或访问 <see cref="TdResult.Rows"/> 时才整体物化。
/// </remarks>
internal sealed class WsRowSource : ITdRowSource
{
    private readonly List<(Byte[] Data, Int32 Offset)> _blocks;
    private readonly TdColumn[] _columns;
    private readonly Int32 _precision;
    private readonly TimeZoneInfo? _timeZone;
    private readonly Int32[] _starts;
    private readonly WsBlockReader?[] _readers;
    private Int32 _lastIndex = -1;

    /// <summary>行数</summary>
    public Int32 RowCount { get; }

    /// <summary>实例化</summary>
    /// <param name="blocks">二进制块及 raw block 偏移</param>
    /// <param name="columns">列元数据</param>
    /// <param name="precision">时间精度</param>
    /// <param name="timeZone">时区</param>
    public WsRowSource(List<(Byte[] Data, Int32 Offset)> blocks, TdColumn[] columns, Int32 precision, TimeZoneInfo? timeZone)
    {
        _blocks = blocks ?? throw new ArgumentNullException(nameof(blocks));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _precision = precision;
        _timeZone = timeZone;

        // 记录每块起始行号，按行号二分定位块
        _starts = new Int32[blocks.Count];
        _readers = new WsBlockReader?[blocks.Count];
        var start = 0;
        for (var i = 0; i < blocks.Count; i++)
        {
            _starts[i] = start;
            start += WsBlockReader.PeekRows(blocks[i].Data, blocks[i].Offset);
        }
        RowCount = start;
    }

    /// <summary>读取单元格</summary>
    /// <param name="row">行号</param>
    /// <param name="column">列号</param>
    /// <returns></returns>
    public Object? GetValue(Int32 row, Int32 column)
    {
        if (row < 0 || row >= RowCount) throw new ArgumentOutOfRangeException(nameof(row));

        var index = FindBlock(row);
        var reader = GetReader(index);

        return reader.Read(row - _starts[index], column);
    }

    /// <summary>定位行所在的块读取器</summary>
    /// <param name="row">行号</param>
    /// <param name="localRow">块内行号</param>
    /// <returns></returns>
    internal WsBlockReader GetBlock(Int32 row, out Int32 localRow)
    {
        var index = FindBlock(row);
        localRow = row - _starts[index];

        return GetReader(index);
    }

    /// <summary>整体物化</summary>
    /// <returns></returns>
    public Object?[][] Materialize()
    {
        var rows = new Object?[RowCount][];
        var offset = 0;
        for (var i = 0; i < _blocks.Count; i++)
        {
            var reader = GetReader(i);
            offset += reader.ReadAll(rows, offset);
        }

        return rows;
    }

    private Int32 FindBlock(Int32 row)
    {
        // 顺序扫描命中同一块的占绝大多数，先试上次命中的块，省掉每次二分
        var cached = _lastIndex;
        if (cached >= 0 && cached < _starts.Length && _starts[cached] <= row && (cached + 1 == _starts.Length || _starts[cached + 1] > row)) return cached;

        var low = 0;
        var high = _starts.Length - 1;
        while (low < high)
        {
            var mid = (low + high + 1) >> 1;
            if (_starts[mid] <= row) low = mid;
            else high = mid - 1;
        }

        _lastIndex = low;
        return low;
    }

    private WsBlockReader GetReader(Int32 index)
    {
        var reader = _readers[index];
        if (reader == null)
        {
            var block = _blocks[index];
            reader = new WsBlockReader(block.Data, block.Offset, block.Data.Length, _columns, _precision, _timeZone);
            _readers[index] = reader;
        }

        return reader;
    }
}
