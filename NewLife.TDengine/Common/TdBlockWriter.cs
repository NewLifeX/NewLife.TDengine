using System.Globalization;
using System.Text;

namespace NewLife.TDengine;

/// <summary>STMT2 参数块写入器</summary>
/// <remarks>
/// 生成与查询结果块同构的原始块：version(4) + length(4) + rows(4) + cols(4) + flag(4) + groupId(8) +
/// 列信息(cols*5) + 列数据长度(cols*4) + 列数据。定长列为 null 位图 + 值，变长列为偏移数组 + 数据区。
/// </remarks>
public static class TdBlockWriter
{
    /// <summary>把行数据编码为 STMT2 绑定块</summary>
    /// <param name="types">列类型</param>
    /// <param name="lengths">列声明长度</param>
    /// <param name="rows">行数据，每行长度等于列数，空值用 <see langword="null"/></param>
    /// <returns></returns>
    public static Byte[] Write(TdDataType[] types, Int32[] lengths, Object?[][] rows)
    {
        if (types == null) throw new ArgumentNullException(nameof(types));
        if (rows == null) throw new ArgumentNullException(nameof(rows));

        var cols = types.Length;
        var rowCount = rows.Length;
        var bitmapLen = (rowCount + 7) >> 3;

        // 逐列编码
        var columns = new Byte[cols][];
        var columnLengths = new Int32[cols];
        for (var col = 0; col < cols; col++)
        {
            columns[col] = WriteColumn(types[col], rowCount, bitmapLen, rows, col);
            columnLengths[col] = columns[col].Length - bitmapLen;
            if (types[col].IsVariableLength()) columnLengths[col] = columns[col].Length;
        }

        var headerSize = 28 + cols * 5 + cols * 4;
        var total = headerSize;
        for (var col = 0; col < cols; col++) total += columns[col].Length;

        var block = new Byte[total];
        // STMT2 绑定块与查询结果块字段顺序相反：长度在前、版本在后（3.3.6.13 实测）
        TdBinary.WriteInt32LE(block, 0, total);
        TdBinary.WriteInt32LE(block, 4, 1);
        TdBinary.WriteInt32LE(block, 8, rowCount);
        TdBinary.WriteInt32LE(block, 12, cols);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);

        var infoOffset = 28;
        for (var col = 0; col < cols; col++)
        {
            // 列信息 5 字节：类型 + 声明长度。定长列填类型宽度，变长列填 0（C 层按此宽度读取）
            var declared = types[col].IsVariableLength() ? 0 : SizeOf(types[col]);
            block[infoOffset + col * 5] = (Byte)types[col];
            TdBinary.WriteInt32LE(block, infoOffset + col * 5 + 1, declared);
            TdBinary.WriteInt32LE(block, infoOffset + cols * 5 + col * 4, columnLengths[col]);
        }

        var offset = headerSize;
        for (var col = 0; col < cols; col++)
        {
            Buffer.BlockCopy(columns[col], 0, block, offset, columns[col].Length);
            offset += columns[col].Length;
        }

        return block;
    }

    private static Byte[] WriteColumn(TdDataType type, Int32 rows, Int32 bitmapLen, Object?[][] data, Int32 col)
    {
        var isVariable = type.IsVariableLength();
        var valueSize = isVariable ? 0 : SizeOf(type);
        var body = new List<Byte>(isVariable ? rows * 16 : bitmapLen + rows * valueSize);
        var bitmap = new Byte[isVariable ? 0 : bitmapLen];
        var values = new MemoryStream();

        if (isVariable)
        {
            // 偏移数组在前，数据区在后
            var offsets = new Int32[rows];
            var payload = new MemoryStream();
            for (var row = 0; row < rows; row++)
            {
                var value = data[row]?[col];
                if (value == null)
                {
                    offsets[row] = -1;
                    continue;
                }

                var bytes = type is TdDataType.NChar
                    ? Encoding.UTF32.GetBytes(Convert.ToString(value, CultureInfo.InvariantCulture) ?? String.Empty)
                    : value as Byte[] ?? Encoding.UTF8.GetBytes(Convert.ToString(value, CultureInfo.InvariantCulture) ?? String.Empty);

                offsets[row] = (Int32)payload.Length;
                if (type is TdDataType.Blob or TdDataType.MediumBlob)
                {
                    payload.Write(BitConverter.GetBytes(bytes.Length), 0, 4);
                }
                else
                {
                    var length = (UInt16)Math.Min(bytes.Length, UInt16.MaxValue);
                    payload.Write(BitConverter.GetBytes(length), 0, 2);
                }
                payload.Write(bytes, 0, bytes.Length);
            }

            var result = new Byte[rows * 4 + payload.Length];
            for (var row = 0; row < rows; row++) TdBinary.WriteInt32LE(result, row * 4, offsets[row]);
            var bytesAll = payload.ToArray();
            Buffer.BlockCopy(bytesAll, 0, result, rows * 4, bytesAll.Length);

            return result;
        }

        for (var row = 0; row < rows; row++)
        {
            var value = data[row]?[col];
            if (value == null)
            {
                // 位图置 1 表示空
                bitmap[row >> 3] |= (Byte)(0x80 >> (row & 7));
                WriteDefault(values, type);
                continue;
            }

            WriteFixed(values, type, value);
        }

        body.AddRange(bitmap);
        body.AddRange(values.ToArray());
        return body.ToArray();
    }

    private static void WriteDefault(MemoryStream stream, TdDataType type)
    {
        var size = SizeOf(type);
        for (var i = 0; i < size; i++) stream.WriteByte(0);
    }

    private static void WriteFixed(MemoryStream stream, TdDataType type, Object value)
    {
        switch (type)
        {
            case TdDataType.Bool:
                stream.WriteByte(Convert.ToBoolean(value, CultureInfo.InvariantCulture) ? (Byte)1 : (Byte)0);
                break;
            case TdDataType.TinyInt:
                stream.WriteByte(unchecked((Byte)Convert.ToSByte(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.UTinyInt:
                stream.WriteByte(Convert.ToByte(value, CultureInfo.InvariantCulture));
                break;
            case TdDataType.SmallInt:
                Write(stream, BitConverter.GetBytes(Convert.ToInt16(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.USmallInt:
                Write(stream, BitConverter.GetBytes(Convert.ToUInt16(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.Int:
                Write(stream, BitConverter.GetBytes(Convert.ToInt32(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.UInt:
                Write(stream, BitConverter.GetBytes(Convert.ToUInt32(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.BigInt:
                Write(stream, BitConverter.GetBytes(Convert.ToInt64(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.UBigInt:
                Write(stream, BitConverter.GetBytes(Convert.ToUInt64(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.Float:
                Write(stream, BitConverter.GetBytes(Convert.ToSingle(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.Double:
                Write(stream, BitConverter.GetBytes(Convert.ToDouble(value, CultureInfo.InvariantCulture)));
                break;
            case TdDataType.Timestamp:
                Write(stream, BitConverter.GetBytes(ToTimestamp(value)));
                break;
            case TdDataType.Decimal64:
                Write(stream, BitConverter.GetBytes(ToDecimal64(value)));
                break;
            case TdDataType.Decimal:
                Write(stream, BitConverter.GetBytes(ToDecimal64(value)));
                Write(stream, BitConverter.GetBytes(0L));
                break;
            default:
                throw new NotSupportedException($"STMT2 暂不支持的列类型：{type}");
        }
    }

    private static void Write(MemoryStream stream, Byte[] bytes) => stream.Write(bytes, 0, bytes.Length);

    private static Int64 ToTimestamp(Object value)
    {
        if (value is DateTime time) return (Int64)(time.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
        if (value is DateTimeOffset offset) return (Int64)(offset.UtcDateTime - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;

        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static Int64 ToDecimal64(Object value)
    {
        if (value is Decimal number)
        {
            // 按 1e8 定点写入，DECIMAL(18,8) 场景足够
            return (Int64)(number * 100000000m);
        }

        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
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
}