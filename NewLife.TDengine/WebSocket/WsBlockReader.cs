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
    {
        _block = block ?? throw new ArgumentNullException(nameof(block));
        _columns = columns ?? throw new ArgumentNullException(nameof(columns));
        _precision = precision;
        _tz = timeZone ?? TimeZoneInfo.Local;

        if (block.Length < HeaderSize) throw new TDengineException("二进制结果块长度不足");

        _rows = ReadInt32(8);
        _cols = ReadInt32(12);
        if (_cols != columns.Length) throw new TDengineException($"结果块列数 {_cols} 与元数据列数 {columns.Length} 不一致");
        if (_rows < 0 || _cols < 0) throw new TDengineException("结果块行数或列数非法");

        _bitmapLen = (_rows + 7) >> 3;
        _offsets = new Int32[_cols + 1];

        var lengthOffset = HeaderSize + _cols * ColInfoSize;
        var dataOffset = lengthOffset + _cols * 4;
        _offsets[0] = dataOffset;
        for (var i = 0; i < _cols; i++)
        {
            var length = ReadInt32(lengthOffset + i * 4);
            var type = _columns[i].DataType;
            _offsets[i + 1] = _offsets[i] + (type.IsVariableLength() ? _rows * 4 + length : _bitmapLen + length);
        }
    }

    /// <summary>读取所有行</summary>
    /// <returns></returns>
    public Object?[][] ReadAll()
    {
        var rows = new Object?[_rows][];
        for (var row = 0; row < _rows; row++)
        {
            var values = new Object?[_cols];
            for (var col = 0; col < _cols; col++)
            {
                values[col] = Read(row, col);
            }
            rows[row] = values;
        }
        return rows;
    }

    /// <summary>读取指定单元格</summary>
    /// <param name="row">行号</param>
    /// <param name="col">列号</param>
    /// <returns></returns>
    public Object? Read(Int32 row, Int32 col)
    {
        if (row < 0 || row >= _rows) throw new ArgumentOutOfRangeException(nameof(row));
        if (col < 0 || col >= _cols) throw new ArgumentOutOfRangeException(nameof(col));

        var column = _columns[col];
        var type = column.DataType;
        if (type == TdDataType.Unknown) type = TdDataTypeHelper.FromCode(_block[HeaderSize + col * ColInfoSize]);

        if (type.IsVariableLength()) return ReadVariable(row, col, type, column);

        if (IsNull(row, col)) return null;

        var start = _offsets[col] + _bitmapLen + row * SizeOf(type);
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
    {
        var offset = ReadInt32(_offsets[col] + row * 4);
        if (offset < 0) return null;

        var start = _offsets[col] + _rows * 4 + offset;
        var isBlob = type is TdDataType.Blob or TdDataType.MediumBlob;
        var length = isBlob ? ReadInt32(start) : ReadUInt16(start);
        var dataStart = start + (isBlob ? 4 : 2);
        if (length <= 0) return type == TdDataType.NChar ? String.Empty : new Byte[0];

        var bytes = new Byte[length];
        Buffer.BlockCopy(_block, dataStart, bytes, 0, length);

        return type switch
        {
            TdDataType.NChar => DecodeUcs4(bytes),
            TdDataType.Binary or TdDataType.Json => bytes,
            _ => bytes,
        };
    }

    private Boolean IsNull(Int32 row, Int32 col)
    {
        var value = _block[_offsets[col] + (row >> 3)];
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

    private static String DecodeUcs4(Byte[] bytes)
    {
        if (bytes.Length % 4 != 0) return Encoding.UTF8.GetString(bytes);

        try
        {
            return Encoding.UTF32.GetString(bytes);
        }
        catch
        {
            return Encoding.UTF8.GetString(bytes);
        }
    }

    private Int32 ReadInt32(Int32 offset) => BitConverter.ToInt32(_block, offset);

    private UInt16 ReadUInt16(Int32 offset) => BitConverter.ToUInt16(_block, offset);
}
