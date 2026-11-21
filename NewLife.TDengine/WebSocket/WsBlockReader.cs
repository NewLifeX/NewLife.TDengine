using System.Globalization;
using System.Numerics;
using System.Text;

namespace NewLife.TDengine.WebSocket;

/// <summary>WebSocket 二进制结果块读取器</summary>
/// <remarks>
/// 解析 taosAdapter 的 raw block。块布局：
/// version(4) + length(4) + rows(4) + cols(4) + hasColumnSegment(4) + groupId(8) +
/// 列信息(cols*5) + 列数据长度(cols*4) + 列数据。
/// 定长列数据为 null 位图 + 定长值；变长列为偏移数组 + 数据区。
/// </remarks>
public sealed class WsBlockReader
{
    private const Int32 HeaderSize = 28;
    private const Int32 ColInfoSize = 5;

    private readonly Byte[] _block;
    private readonly Int32 _start;
    private readonly Int32 _length;
    private readonly TdColumn[] _columns;
    private readonly Int32 _precision;
    private readonly TimeZoneInfo _tz;
    private readonly Int32 _rows;
    private readonly Int32 _cols;
    private readonly Int32[] _offsets;
    private readonly Int32 _bitmapLen;

    /// <summary>行数</summary>
    public Int32 Rows => _rows;

    /// <summary>列数</summary>
    public Int32 Columns => _cols;

    /// <summary>实例化</summary>
    /// <param name="block">二进制块</param>
    /// <param name="columns">查询返回的列元数据</param>
    /// <param name="precision">时间精度。0 毫秒、1 微秒、2 纳秒</param>
    /// <param name="timeZone">时区。默认本地时区</param>
    public WsBlockReader(Byte[] block, TdColumn[] columns, Int32 precision, TimeZoneInfo? timeZone = null)
        : this(block, 0, block?.Length ?? 0, columns, precision, timeZone) { }

    /// <summary>实例化</summary>
    /// <param name="block">消息缓冲</param>
    /// <param name="offset">块起始偏移。fetch_block 响应前 16 字节为耗时与结果编号</param>
    /// <param name="length">消息总长度</param>
    /// <param name="columns">查询返回的列元数据</param>
    /// <param name="precision">时间精度。0 毫秒、1 微秒、2 纳秒</param>
    /// <param name="timeZone">时区。默认本地时区</param>
    public WsBlockReader(Byte[] block, Int32 offset, Int32 length, TdColumn[] columns, Int32 precision, TimeZoneInfo? timeZone = null)
    {
        _block = block ?? throw new ArgumentNullException(nameof(block));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _precision = precision;
        _tz = timeZone ?? TimeZoneInfo.Local;

        if (offset < 0 || offset > block.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        _start = offset;
        _length = Math.Min(length, block.Length) - offset;
        if (_length < HeaderSize) throw new TDengineException("二进制结果块长度不足");

        _rows = ReadInt32(8);
        _cols = ReadInt32(12);
        if (_cols != columns.Length) throw new TDengineException($"结果块列数 {_cols} 与元数据列数 {columns.Length} 不一致");
        if (_rows < 0 || _cols < 0) throw new TDengineException("结果块行数或列数非法");

        _bitmapLen = (_rows + 7) >> 3;

        var lengthOffset = HeaderSize + _cols * ColInfoSize;
        var dataOffset = lengthOffset + _cols * 4;
        _offsets = new Int32[_cols + 1];
        _offsets[0] = dataOffset;
        for (var i = 0; i < _cols; i++)
        {
            var type = _columns[i].DataType;
            if (type == TdDataType.Unknown) type = TdDataTypeHelper.FromCode(ReadByte(HeaderSize + i * ColInfoSize));

            // 列长度数组保存“值区”字节数（定长列为 rows*size，变长列为含逐值长度前缀的数据区）。
            // 列数据前置元信息：定长列为 null 位图，变长列为 rows*4 的偏移数组（无位图）。
            var colSize = ReadColSize(lengthOffset + i * 4);
            var meta = type.IsVariableLength() ? _rows * 4 : _bitmapLen;
            _offsets[i + 1] = _offsets[i] + meta + colSize;

            // DECIMAL 的 scale/precision 不在 WS 查询元数据里，由结果块的列信息携带：scale(1) + precision(1)
            if (type is TdDataType.Decimal or TdDataType.Decimal64)
            {
                if (_columns[i].Scale == 0) _columns[i].Scale = ReadByte(HeaderSize + i * ColInfoSize + 1);
                if (_columns[i].Precision == 0) _columns[i].Precision = ReadByte(HeaderSize + i * ColInfoSize + 2);
            }
        }
    }

    /// <summary>读取指定位置的单字节</summary>
    private Byte ReadByte(Int32 offset) => _block[_start + offset];

    /// <summary>读取列长度。不同版本可能以宿主字节序或网络字节序写入，取合理者</summary>
    private Int32 ReadColSize(Int32 offset)
    {
        var value = ReadInt32(offset);
        if (value >= 0 && value <= _length) return value;

        var bigEndian = (ReadByte(offset) << 24) | (ReadByte(offset + 1) << 16) | (ReadByte(offset + 2) << 8) | ReadByte(offset + 3);
        if (bigEndian >= 0 && bigEndian <= _length) return bigEndian;

        return Math.Max(0, Math.Min(value, _length));
    }

    /// <summary>读取所有行</summary>
    /// <returns></returns>
    public Object?[][] ReadAll()
    {
        var rows = new Object?[_rows][];
        ReadAll(rows, 0);

        return rows;
    }

    /// <summary>把行写入目标数组</summary>
    /// <param name="rows">目标数组</param>
    /// <param name="offset">写入起始位置</param>
    /// <returns>写入行数</returns>
    public Int32 ReadAll(Object?[][] rows, Int32 offset)
    {
        if (rows == null) throw new ArgumentNullException(nameof(rows));
        if (offset < 0 || offset + _rows > rows.Length) throw new ArgumentOutOfRangeException(nameof(offset));

        for (var row = 0; row < _rows; row++)
        {
            var values = new Object?[_cols];
            for (var col = 0; col < _cols; col++)
            {
                values[col] = Read(row, col);
            }
            rows[offset + row] = values;
        }

        return _rows;
    }

    /// <summary>读取块头中的行数</summary>
    /// <param name="block">消息缓冲</param>
    /// <param name="offset">块起始偏移</param>
    /// <returns>行数</returns>
    public static Int32 PeekRows(Byte[] block, Int32 offset)
    {
        if (block == null) throw new ArgumentNullException(nameof(block));
        if (offset < 0 || offset + HeaderSize > block.Length) return 0;

        var rows = BitConverter.ToInt32(block, offset + 8);
        if (rows >= 0 && rows <= block.Length) return rows;

        // 兼容网络字节序
        var bigEndian = (block[offset + 8] << 24) | (block[offset + 9] << 16) | (block[offset + 10] << 8) | block[offset + 11];
        return bigEndian >= 0 && bigEndian <= block.Length ? bigEndian : 0;
    }

    /// <summary>读取指定单元格的列类型</summary>
    /// <param name="col">列号</param>
    /// <returns></returns>
    public TdDataType GetColumnType(Int32 col)
    {
        var type = _columns[col].DataType;
        return type == TdDataType.Unknown ? TdDataTypeHelper.FromCode(ReadByte(HeaderSize + col * ColInfoSize)) : type;
    }

    /// <summary>读取 32 位整数。列类型可直接安全转换时成功，否则返回 <see langword="false"/> 由调用方回退</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <param name="value">值</param>
    /// <returns></returns>
    public Boolean TryReadInt32(Int32 row, Int32 col, out Int32 value)
    {
        value = 0;
        if (row < 0 || row >= _rows || col < 0 || col >= _cols) return false;

        var type = GetColumnType(col);
        if (type is not (TdDataType.Int or TdDataType.SmallInt or TdDataType.USmallInt or TdDataType.TinyInt or TdDataType.UTinyInt)) return false;
        if (IsNull(row, col)) return false;

        var start = _start + _offsets[col] + _bitmapLen + row * SizeOf(type);
        value = type switch
        {
            TdDataType.Int => BitConverter.ToInt32(_block, start),
            TdDataType.SmallInt => BitConverter.ToInt16(_block, start),
            TdDataType.USmallInt => BitConverter.ToUInt16(_block, start),
            TdDataType.TinyInt => (SByte)_block[start],
            _ => _block[start],
        };

        return true;
    }

    /// <summary>读取 64 位整数。列类型可直接安全转换时成功，否则返回 <see langword="false"/> 由调用方回退</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <param name="value">值</param>
    /// <returns></returns>
    public Boolean TryReadInt64(Int32 row, Int32 col, out Int64 value)
    {
        value = 0;
        if (row < 0 || row >= _rows || col < 0 || col >= _cols) return false;

        var type = GetColumnType(col);
        if (type is not (TdDataType.BigInt or TdDataType.Int or TdDataType.UInt or TdDataType.SmallInt or TdDataType.USmallInt or TdDataType.TinyInt or TdDataType.UTinyInt)) return false;
        if (IsNull(row, col)) return false;

        var start = _start + _offsets[col] + _bitmapLen + row * SizeOf(type);
        value = type switch
        {
            TdDataType.BigInt => BitConverter.ToInt64(_block, start),
            TdDataType.Int => BitConverter.ToInt32(_block, start),
            TdDataType.UInt => BitConverter.ToUInt32(_block, start),
            TdDataType.SmallInt => BitConverter.ToInt16(_block, start),
            TdDataType.USmallInt => BitConverter.ToUInt16(_block, start),
            TdDataType.TinyInt => (SByte)_block[start],
            _ => _block[start],
        };

        return true;
    }

    /// <summary>读取布尔值</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <param name="value">值</param>
    /// <returns></returns>
    public Boolean TryReadBoolean(Int32 row, Int32 col, out Boolean value)
    {
        value = false;
        if (row < 0 || row >= _rows || col < 0 || col >= _cols) return false;
        if (GetColumnType(col) != TdDataType.Bool || IsNull(row, col)) return false;

        value = _block[_start + _offsets[col] + _bitmapLen + row] != 0;
        return true;
    }

    /// <summary>读取双精度浮点数</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <param name="value">值</param>
    /// <returns></returns>
    public Boolean TryReadDouble(Int32 row, Int32 col, out Double value)
    {
        value = 0;
        if (row < 0 || row >= _rows || col < 0 || col >= _cols) return false;

        var type = GetColumnType(col);
        if (type is not (TdDataType.Double or TdDataType.Float) || IsNull(row, col)) return false;

        var start = _start + _offsets[col] + _bitmapLen + row * SizeOf(type);
        value = type == TdDataType.Double ? BitConverter.ToDouble(_block, start) : BitConverter.ToSingle(_block, start);
        return true;
    }

    /// <summary>读取时间戳列</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <param name="value">值</param>
    /// <returns></returns>
    public Boolean TryReadDateTime(Int32 row, Int32 col, out DateTime value)
    {
        value = default;
        if (row < 0 || row >= _rows || col < 0 || col >= _cols) return false;
        if (GetColumnType(col) != TdDataType.Timestamp || IsNull(row, col)) return false;

        value = ToDateTime(BitConverter.ToInt64(_block, _start + _offsets[col] + _bitmapLen + row * 8));
        return true;
    }

    /// <summary>读取字符串列。直接解码，不产生中间字节数组</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <param name="value">值</param>
    /// <returns></returns>
    public Boolean TryReadString(Int32 row, Int32 col, out String value)
    {
        value = String.Empty;
        if (row < 0 || row >= _rows || col < 0 || col >= _cols) return false;
        if (GetColumnType(col) != TdDataType.NChar) return false;

        var offset = ReadInt32(_offsets[col] + row * 4);
        if (offset < 0) return false;

        var start = _offsets[col] + _rows * 4 + offset;
        if (start < 0 || start + 2 > _length) return false;

        var length = ReadUInt16(start);
        var dataStart = start + 2;
        if (length > 0 && dataStart + length > _length) return false;

        value = DecodeNChar(_block, _start + dataStart, length);
        return true;
    }

    /// <summary>读取指定单元格</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <returns></returns>
    public Object? Read(Int32 row, Int32 col)
    {        if (row < 0 || row >= _rows) throw new ArgumentOutOfRangeException(nameof(row));
        if (col < 0 || col >= _cols) throw new ArgumentOutOfRangeException(nameof(col));

        var column = _columns[col];
        var type = column.DataType;
        if (type == TdDataType.Unknown) type = TdDataTypeHelper.FromCode(ReadByte(HeaderSize + col * ColInfoSize));

        if (type.IsVariableLength()) return ReadVariable(row, col, type, column);

        if (IsNull(row, col)) return null;

        var start = _start + _offsets[col] + _bitmapLen + row * SizeOf(type);
        return type switch
        {
            TdDataType.Bool => _block[start] != 0,
            TdDataType.TinyInt => (SByte)_block[start],
            TdDataType.UTinyInt => _block[start],
            TdDataType.SmallInt => BitConverter.ToInt16(_block, start),
            TdDataType.USmallInt => BitConverter.ToUInt16(_block, start),
            TdDataType.Int => BitConverter.ToInt32(_block, start),
            TdDataType.UInt => BitConverter.ToUInt32(_block, start),
            TdDataType.BigInt => BitConverter.ToInt64(_block, start),
            TdDataType.UBigInt => BitConverter.ToUInt64(_block, start),
            TdDataType.Float => BitConverter.ToSingle(_block, start),
            TdDataType.Double => BitConverter.ToDouble(_block, start),
            TdDataType.Timestamp => ToDateTime(BitConverter.ToInt64(_block, start)),
            TdDataType.Decimal64 => ToDecimal64(start, column.Scale),
            TdDataType.Decimal => ToDecimal128(start, column.Scale),
            _ => null,
        };
    }

    private Object? ReadVariable(Int32 row, Int32 col, TdDataType type, TdColumn column)
    {        // 变长列没有 null 位图，列数据前是 rows*4 的偏移数组，-1 表示空
        var offset = ReadInt32(_offsets[col] + row * 4);
        if (offset < 0) return null;

        var start = _offsets[col] + _rows * 4 + offset;
        var isBlob = type is TdDataType.Blob or TdDataType.MediumBlob;
        var prefix = isBlob ? 4 : 2;
        if (start < 0 || start + prefix > _length)
            throw new TDengineException($"变长列偏移越界：col={col} row={row} type={type} start={start} offset={offset} rows={_rows} cols={_cols} blockLength={_length}");
        var length = isBlob ? ReadInt32(start) : ReadUInt16(start);
        var dataStart = start + prefix;
        if (length <= 0) return type == TdDataType.NChar ? String.Empty : new Byte[0];
        if (dataStart + length > _length)
            throw new TDengineException($"变长列长度越界：col={col} row={row} start={dataStart} length={length} blockLength={_length}");

        // NCHAR 直接从块内解码，省掉一次中间字节数组复制
        if (type == TdDataType.NChar) return DecodeNChar(_block, _start + dataStart, length);

        var bytes = new Byte[length];
        Buffer.BlockCopy(_block, _start + dataStart, bytes, 0, length);

        return bytes;
    }

    /// <summary>解码 NCHAR 单元格</summary>
    /// <remarks>
    /// TDengine 3.x 的 NCHAR 以 UTF-32LE 存储，定长列尾部带 0 填充。
    /// 先按 4 字节单位截掉填充，再一次性构造字符串：编码器的通用路径要为每个字符走一遍回退缓冲，
    /// 十万行字符串列实测 22.1 MB / 16.9 ms，直构只需 4.6 MB / 2.0 ms。
    /// </remarks>
    internal static String DecodeNChar(Byte[] block, Int32 offset, Int32 length)
    {
        if (length <= 0) return String.Empty;
        if (length < 4 || length % 4 != 0) return Encoding.UTF8.GetString(block, offset, length).TrimEnd('\0');

        // 定长列的尾部补零；按整码点截断，避免切坏字符
        while (length >= 4 && BitConverter.ToUInt32(block, offset + length - 4) == 0) length -= 4;

        if (length == 0) return String.Empty;

        var count = length / 4;

        // 全是 BMP 码点时一个码点就是一个字符，逐码点构造可省掉编码器的回退缓冲
        var wide = false;
        for (var i = 0; i < count; i++)
        {
            if (BitConverter.ToUInt32(block, offset + i * 4) > 0xFFFF)
            {
                wide = true;
                break;
            }
        }

        if (!wide)
        {
#if NETSTANDARD2_1_OR_GREATER || NETCOREAPP
            return String.Create(count, (block, offset), static (chars, state) =>
            {
                for (var i = 0; i < chars.Length; i++) chars[i] = (Char)BitConverter.ToUInt32(state.block, state.offset + i * 4);
            });
#else
            var chars = new Char[count];
            for (var i = 0; i < count; i++) chars[i] = (Char)BitConverter.ToUInt32(block, offset + i * 4);

            return new String(chars);
#endif
        }

        // 含 BMP 以外的码点（如 emoji）时展开成代理对
        var builder = new StringBuilder(count + 4);
        for (var i = 0; i < count; i++)
        {
            var code = BitConverter.ToUInt32(block, offset + i * 4);
            if (code <= 0xFFFF)
            {
                builder.Append((Char)code);
                continue;
            }

            code -= 0x10000;
            builder.Append((Char)(0xD800 + (code >> 10)));
            builder.Append((Char)(0xDC00 + (code & 0x3FF)));
        }

        return builder.ToString();
    }

    private Boolean IsNull(Int32 row, Int32 col)
    {
        var value = _block[_start + _offsets[col] + (row >> 3)];
        var bit = 1 << (7 - (row & 7));
        return (value & bit) == bit;
    }

    private static Int32 SizeOf(TdDataType type) => type switch
    {
        TdDataType.Bool or TdDataType.TinyInt or TdDataType.UTinyInt => 1,
        TdDataType.SmallInt or TdDataType.USmallInt => 2,
        TdDataType.Int or TdDataType.UInt or TdDataType.Float => 4,
        TdDataType.BigInt or TdDataType.UBigInt or TdDataType.Double or TdDataType.Timestamp or TdDataType.Decimal64 => 8,
        TdDataType.Decimal => 16,
        _ => 1,
    };

    private DateTime ToDateTime(Int64 value)
    {
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var utc = _precision switch
        {
            1 => epoch.AddTicks(value * 10),
            2 => epoch.AddTicks(value / 100),
            _ => epoch.AddMilliseconds(value),
        };
        return TimeZoneInfo.ConvertTimeFromUtc(utc, _tz);
    }

    private Object ToDecimal64(Int32 start, Byte scale)
    {
        var value = BitConverter.ToInt64(_block, start);
        var negative = value < 0;
        var abs = negative ? unchecked((UInt64)(-value)) : (UInt64)value;
        var lo = (Int32)(abs & UInt32.MaxValue);
        var mid = (Int32)((abs >> 32) & UInt32.MaxValue);
        return new Decimal(lo, mid, 0, negative, scale);
    }

    private Object ToDecimal128(Int32 start, Byte scale)
    {
        var lower = BitConverter.ToUInt64(_block, start);
        var upper = BitConverter.ToUInt64(_block, start + 8);
        var negative = (Int64)upper < 0;
        if (negative)
        {
            lower = 0UL - lower;
            var borrow = lower > 0UL ? 1UL : 0UL;
            upper = 0UL - upper - borrow;
        }

        if (upper > UInt32.MaxValue)
        {
            var text = FormatI128((Int64)upper, lower);
            return FormatDecimal(text, scale);
        }

        return new Decimal((Int32)(lower & UInt32.MaxValue), (Int32)((lower >> 32) & UInt32.MaxValue), (Int32)upper, negative, scale);
    }

    private static String FormatI128(Int64 high, UInt64 low)
    {
        var value = (new BigInteger(high) << 64) | new BigInteger(low);
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static String FormatDecimal(String text, Byte scale)
    {
        if (scale == 0) return text;

        var negative = text.StartsWith("-", StringComparison.Ordinal);
        var digits = negative ? text.Substring(1) : text;
        if (digits.Length <= scale) digits = new String('0', scale - digits.Length + 1) + digits;

        var integer = digits.Substring(0, digits.Length - scale);
        var fraction = digits.Substring(digits.Length - scale);
        return (negative ? "-" : String.Empty) + integer + "." + fraction;
    }

    private Int32 ReadInt32(Int32 offset) => BitConverter.ToInt32(_block, _start + offset);

    private UInt16 ReadUInt16(Int32 offset) => BitConverter.ToUInt16(_block, _start + offset);
}
