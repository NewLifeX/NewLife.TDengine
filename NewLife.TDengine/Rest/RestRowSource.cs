namespace NewLife.TDengine.Rest;

/// <summary>REST 显式结果数据源</summary>
/// <remarks>
/// 按需解码：只保留响应正文与各行的起始位置，取值时才把单个单元格解析成对象。
/// 十万行宽表响应约 10 MB 正文，预扫描行首只需一份 Int32 数组，避免预先构造整份行数组
/// （实测十万行结果集内存占用由 26.6 MB 降到 7 MB 量级）。
/// </remarks>
internal sealed class RestRowSource : ITdRowSource
{
    private readonly Byte[] _body;
    private readonly Int32 _dataStart;
    private readonly Int32 _dataLength;
    private readonly TdColumn[] _columns;
    private readonly Int32[] _starts;
    private readonly RowCache _cache;

    /// <summary>行数</summary>
    public Int32 RowCount => _starts.Length;

    /// <summary>实例化</summary>
    /// <param name="body">响应正文</param>
    /// <param name="dataStart">data 数组起始位置</param>
    /// <param name="dataLength">data 数组长度</param>
    /// <param name="columns">列元数据</param>
    /// <param name="starts">各行起始位置</param>
    public RestRowSource(Byte[] body, Int32 dataStart, Int32 dataLength, TdColumn[] columns, Int32[] starts)
    {
        _body = body;
        _dataStart = dataStart;
        _dataLength = dataLength;
        _columns = columns;
        _starts = starts;
        _cache = new RowCache(columns.Length);
    }

    /// <summary>预扫描 data 数组，记录每行起始位置</summary>
    /// <param name="body">响应正文</param>
    /// <param name="start">data 数组起始位置</param>
    /// <param name="length">data 数组长度</param>
    /// <param name="columns">列元数据</param>
    /// <returns>非数组或格式异常时返回 <see langword="null"/></returns>
    public static RestRowSource? Create(Byte[] body, Int32 start, Int32 length, TdColumn[] columns)
    {
        var reader = new TdJsonReader(body, start, length);
        if (!reader.BeginArray()) return null;

        // Position 相对 data 起点，这里换算成正文绝对位置，后续直接按绝对位置切行
        var starts = new List<Int32>();
        while (reader.TryReadNextArrayItem())
        {
            starts.Add(start + reader.Position);
            reader.SkipValue();
        }

        return new RestRowSource(body, start, length, columns, starts.ToArray());
    }

    /// <summary>读取单元格</summary>
    /// <param name="row">行号</param>
    /// <param name="column">列号</param>
    /// <returns></returns>
    public Object? GetValue(Int32 row, Int32 column)
    {
        if (row < 0 || row >= _starts.Length) throw new ArgumentOutOfRangeException(nameof(row));
        if (column < 0 || column >= _columns.Length) throw new ArgumentOutOfRangeException(nameof(column));

        var cache = _cache;

        // 只取一列的场景（如 SELECT 只读某个指标）不要顺带解码整行，否则字符串列白解一遍
        if (Volatile.Read(ref cache.Index) != row)
        {
            var single = ReadCell(row, column);
            cache.Set(row, column, single);

            return single;
        }

        if (cache.Decoded[column]) return cache.Values[column];

        // 同一行的第二列才开始整行解码，之后逐列命中（宽表原本是 O(列数²) 次扫描）
        DecodeRow(row);

        return cache.Values[column];
    }

    /// <summary>读取整行</summary>
    /// <param name="row">行号</param>
    /// <param name="values">目标数组</param>
    /// <param name="count">最多写入的列数</param>
    public void ReadRow(Int32 row, Object?[] values, Int32 count)
    {
        if (row < 0 || row >= _starts.Length) throw new ArgumentOutOfRangeException(nameof(row));

        var reader = CreateRowReader(row);
        if (!reader.BeginArray()) return;

        var limit = Math.Min(count, _columns.Length);
        for (var i = 0; i < limit; i++)
        {
            if (!reader.TryReadNextArrayItem()) return;

            values[i] = RestResponseReader.ReadCell(ref reader, _columns[i]);
        }
    }

    /// <summary>读取单个单元格</summary>
    /// <param name="row">行号</param>
    /// <param name="column">列号</param>
    /// <returns></returns>
    private Object? ReadCell(Int32 row, Int32 column)
    {
        var reader = CreateRowReader(row);
        if (!reader.BeginArray()) return null;

        for (var i = 0; i < column; i++)
        {
            if (!reader.TryReadNextArrayItem()) return null;

            reader.SkipValue();
        }

        return reader.TryReadNextArrayItem() ? RestResponseReader.ReadCell(ref reader, _columns[column]) : null;
    }

    /// <summary>解码整行并写进最近行缓存</summary>
    /// <param name="row">行号</param>
    /// <returns></returns>
    private Object?[] DecodeRow(Int32 row)
    {
        // 复用同一份缓冲，先置无效再写，写完最后发布行号，避免读到半新半旧的行
        var cache = _cache;
        Volatile.Write(ref cache.Index, -1);

        var reader = CreateRowReader(row);
        if (reader.BeginArray())
        {
            for (var i = 0; i < cache.Values.Length; i++)
            {
                if (!reader.TryReadNextArrayItem()) break;

                // 已经单独取过的列只跳过，不重复分配
                if (cache.Decoded[i]) reader.SkipValue();
                else cache.Values[i] = RestResponseReader.ReadCell(ref reader, _columns[i]);

                cache.Decoded[i] = true;
            }
        }

        Volatile.Write(ref cache.Index, row);

        return cache.Values;
    }

    /// <summary>整体物化为行数组</summary>
    /// <returns></returns>
    public Object?[][] Materialize() => RestResponseReader.ParseRows(_body, _dataStart, _dataLength, _starts.Length, _columns);

    /// <summary>最近访问的行。行号最后发布，多线程乱序读取最多退化为重新解码</summary>
    private sealed class RowCache
    {
        public Int32 Index = -1;
        public readonly Object?[] Values;
        public readonly Boolean[] Decoded;

        public RowCache(Int32 count)
        {
            Values = new Object?[count];
            Decoded = new Boolean[count];
        }

        /// <summary>记录单列结果，清掉同一行此前的解码标记</summary>
        public void Set(Int32 row, Int32 column, Object? value)
        {
            Volatile.Write(ref Index, -1);
            Values[column] = value;
            for (var i = 0; i < Decoded.Length; i++) Decoded[i] = i == column;
            Volatile.Write(ref Index, row);
        }
    }

    /// <summary>定位到指定行</summary>
    /// <param name="row">行号</param>
    /// <returns></returns>
    private TdJsonReader CreateRowReader(Int32 row)
    {
        var start = _starts[row];
        var end = row + 1 < _starts.Length ? _starts[row + 1] : _dataStart + _dataLength;

        return new TdJsonReader(_body, start, end - start);
    }
}
