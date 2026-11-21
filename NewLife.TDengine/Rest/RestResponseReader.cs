using System.Globalization;
using System.Text;

namespace NewLife.TDengine.Rest;

/// <summary>REST 响应解析</summary>
/// <remarks>
/// 直接按 UTF-8 字节解析 taosAdapter 的 JSON 响应：两阶段扫描顶层字段，先确定 column_meta 与 data 的位置，
/// 再按列类型把每个单元格写入 <see cref="TdResult"/>，避免通用 JsonParser 产生字典、列表与装箱中间对象。
/// </remarks>
internal static class RestResponseReader
{
    /// <summary>解析响应正文</summary>
    /// <param name="body">UTF-8 响应正文</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <returns></returns>
    public static TdResult Parse(Byte[] body, Int32 statusCode)
    {
        if (body == null) throw new ArgumentNullException(nameof(body));
        if (body.Length == 0) throw new TDengineException($"REST 响应为空（HTTP {statusCode}）");

        var reader = new TdJsonReader(body);
        if (!reader.BeginObject()) throw new TDengineException($"无法解析 REST 响应：{Preview(body)}");

        var code = 0;
        String? desc = null;
        Int64? rowsField = null;
        var hasMeta = false;
        var metaStart = 0;
        var metaLength = 0;
        var metaCount = 0;
        var hasData = false;
        var dataStart = 0;
        var dataLength = 0;
        var dataCount = 0;

        while (reader.TryReadProperty())
        {
            if (reader.PropertyNameEquals("code"u8))
            {
                reader.ReadInt32(out code);
            }
            else if (reader.PropertyNameEquals("desc"u8))
            {
                reader.ReadString(out desc);
            }
            else if (reader.PropertyNameEquals("rows"u8))
            {
                if (reader.ReadInt64(out var rowsValue)) rowsField = rowsValue;
            }
            else if (reader.PropertyNameEquals("column_meta"u8))
            {
                if (reader.TryReadValueRange(out metaStart, out var end, out metaCount))
                {
                    metaLength = end - metaStart;
                    hasMeta = true;
                }
            }
            else if (reader.PropertyNameEquals("data"u8))
            {
                if (reader.TryReadValueRange(out dataStart, out var end, out dataCount))
                {
                    dataLength = end - dataStart;
                    hasData = true;
                }
            }
            else
            {
                reader.SkipValue();
            }
        }

        if (code != 0)
        {
            var message = desc;
            if (message.IsNullOrEmpty()) message = Preview(body);

            throw new TDengineException(code, message);
        }

        // 报文被截断时不允许静默返回空结果
        if (!reader.IsClosed) throw new TDengineException($"无法解析 REST 响应：{Preview(body)}");

        var columns = hasMeta ? ParseColumns(body, metaStart, metaLength, metaCount) : [];

        // 按需解码：只记录行首位置，访问具体单元格时才解析，避免大结果集预先构造整份行数组
        var source = hasData && columns.Length > 0 ? RestRowSource.Create(body, dataStart, dataLength, columns) : null;
        var result = source != null ? TdResult.FromSource(columns, source) : new TdResult { Columns = columns };
        if (source == null && hasData && columns.Length == 0) result.Rows = ParseRows(body, dataStart, dataLength, dataCount, []);

        if (rowsField.HasValue) result.AffectedRows = rowsField.Value;

        if (columns.Length == 1 && columns[0].Name.EqualIgnoreCase("affected_rows"))
        {
            result.IsUpdate = true;
            if (result.RowCount > 0)
            {
                var value = source != null ? source.GetValue(0, 0) : result.Rows[0][0];
                result.AffectedRows = ToInt64(value);
            }
        }

        return result;
    }

    private static TdColumn[] ParseColumns(Byte[] body, Int32 start, Int32 length, Int32 count)
    {
        var reader = new TdJsonReader(body, start, length);
        if (!reader.BeginArray()) return [];

        var columns = new List<TdColumn>(count > 0 ? count : 0);
        while (reader.TryReadNextArrayItem())
        {
            if (!reader.BeginArray())
            {
                reader.SkipValue();
                continue;
            }

            String? name = null;
            String? typeName = null;
            var size = 0;
            var index = 0;
            while (reader.TryReadNextArrayItem())
            {
                if (index == 0)
                {
                    reader.ReadString(out name);
                }
                else if (index == 1)
                {
                    reader.ReadString(out typeName);
                }
                else if (index == 2)
                {
                    if (!reader.ReadInt32(out size)) reader.SkipValue();
                }
                else
                {
                    reader.SkipValue();
                }
                index++;
            }

            var type = TdDataTypeHelper.Parse(typeName);
            var column = new TdColumn
            {
                Name = name ?? String.Empty,
                DataType = type,
                Length = size,
            };
            if (type == TdDataType.Decimal)
            {
                TdDataTypeHelper.ParseDecimal(typeName, out var precision, out var scale);
                column.Precision = precision;
                column.Scale = scale;
            }
            columns.Add(column);
        }

        return columns.ToArray();
    }

    internal static Object?[][] ParseRows(Byte[] body, Int32 start, Int32 length, Int32 count, TdColumn[] columns)
    {
        var reader = new TdJsonReader(body, start, length);
        if (!reader.BeginArray()) return [];

        var rows = new Object?[count][];
        var actual = 0;
        while (reader.TryReadNextArrayItem())
        {
            if (!reader.BeginArray())
            {
                reader.SkipValue();
                continue;
            }

            var values = new Object?[columns.Length];
            for (var i = 0; i < columns.Length; i++)
            {
                if (!reader.TryReadNextArrayItem()) break;

                values[i] = ReadCell(ref reader, columns[i]);
            }
            while (reader.TryReadNextArrayItem()) reader.SkipValue();

            if (actual >= rows.Length) Array.Resize(ref rows, actual + 1);
            rows[actual++] = values;
        }

        if (actual != rows.Length) Array.Resize(ref rows, actual);
        return rows;
    }

    internal static Object? ReadCell(ref TdJsonReader reader, TdColumn column)
    {
        if (reader.TryReadNull()) return null;

        switch (column.DataType)
        {
            case TdDataType.Timestamp:
                return ReadTimestampCell(ref reader);
            case TdDataType.Bool:
                return ReadBooleanCell(ref reader);
            case TdDataType.TinyInt:
            case TdDataType.SmallInt:
            case TdDataType.Int:
            case TdDataType.BigInt:
                return ReadIntegerCell(ref reader, column.DataType);
            case TdDataType.UTinyInt:
            case TdDataType.USmallInt:
            case TdDataType.UInt:
            case TdDataType.UBigInt:
                return ReadUnsignedCell(ref reader, column.DataType);
            case TdDataType.Float:
            case TdDataType.Double:
                return ReadDoubleCell(ref reader, column.DataType);
            case TdDataType.Decimal:
            case TdDataType.Decimal64:
                return ReadDecimalCell(ref reader);
            case TdDataType.Binary:
            case TdDataType.Json:
                if (reader.PeekByte() == (Byte)'"') return reader.ReadStringBytes(out var bytes) ? bytes : null;
                return ReadGeneric(ref reader);
            case TdDataType.NChar:
                if (reader.PeekByte() == (Byte)'"') return reader.ReadString(out var text) ? text : null;
                return ReadGeneric(ref reader);
            case TdDataType.VarBinary:
            case TdDataType.Geometry:
            case TdDataType.Blob:
            case TdDataType.MediumBlob:
                if (reader.PeekByte() == (Byte)'"') return reader.ReadStringBytes(out var hex) ? FromHex(hex) : null;
                return ReadGeneric(ref reader);
            default:
                return ReadGeneric(ref reader);
        }
    }

    private static Object? ReadBooleanCell(ref TdJsonReader reader)
    {
        var ch = reader.PeekByte();
        if (ch == (Byte)'"')
        {
            if (!reader.ReadString(out var text) || text == null) return null;

            return text.EqualIgnoreCase("true") || text == "1";
        }
        if (reader.MatchLiteral("true"u8)) return true;
        if (reader.MatchLiteral("false"u8)) return false;
        if (reader.TryReadNumberRange(out var start, out var length))
        {
            var token = reader.Slice(start, length);
            if (TdJsonReader.TryParseInt64(token, out var integer)) return integer != 0;
            if (TdJsonReader.TryParseDouble(token, out var number)) return number != 0;

            return null;
        }

        return ReadGeneric(ref reader);
    }

    private static Object? ReadIntegerCell(ref TdJsonReader reader, TdDataType type)
    {
        if (reader.PeekByte() == (Byte)'"')
        {
            if (!reader.ReadString(out var text) || text == null) return null;

            return type switch
            {
                TdDataType.TinyInt => (Object)Convert.ToSByte(text, CultureInfo.InvariantCulture),
                TdDataType.SmallInt => (Object)Convert.ToInt16(text, CultureInfo.InvariantCulture),
                TdDataType.Int => (Object)Convert.ToInt32(text, CultureInfo.InvariantCulture),
                _ => Convert.ToInt64(text, CultureInfo.InvariantCulture),
            };
        }
        if (!reader.TryReadNumberRange(out var start, out var length)) return ReadGeneric(ref reader);

        var token = reader.Slice(start, length);
        if (TdJsonReader.TryParseInt64(token, out var value))
        {
            return type switch
            {
                TdDataType.TinyInt => (Object)Convert.ToSByte(value),
                TdDataType.SmallInt => (Object)Convert.ToInt16(value),
                TdDataType.Int => (Object)Convert.ToInt32(value),
                _ => value,
            };
        }

        // 超出 Int64 时退回无符号或浮点，避免解析错位
        if (TdJsonReader.TryParseUInt64(token, out var unsigned)) return unsigned;
        if (TdJsonReader.TryParseDouble(token, out var number)) return number;

        return null;
    }

    private static Object? ReadUnsignedCell(ref TdJsonReader reader, TdDataType type)
    {
        if (reader.PeekByte() == (Byte)'"')
        {
            if (!reader.ReadString(out var text) || text == null) return null;

            return type switch
            {
                TdDataType.UTinyInt => (Object)Convert.ToByte(text, CultureInfo.InvariantCulture),
                TdDataType.USmallInt => (Object)Convert.ToUInt16(text, CultureInfo.InvariantCulture),
                TdDataType.UInt => (Object)Convert.ToUInt32(text, CultureInfo.InvariantCulture),
                _ => Convert.ToUInt64(text, CultureInfo.InvariantCulture),
            };
        }
        if (!reader.TryReadNumberRange(out var start, out var length)) return ReadGeneric(ref reader);

        var token = reader.Slice(start, length);
        if (TdJsonReader.TryParseUInt64(token, out var value))
        {
            return type switch
            {
                TdDataType.UTinyInt => (Object)Convert.ToByte(value),
                TdDataType.USmallInt => (Object)Convert.ToUInt16(value),
                TdDataType.UInt => (Object)Convert.ToUInt32(value),
                _ => value,
            };
        }

        if (TdJsonReader.TryParseInt64(token, out var signed)) return signed;
        if (TdJsonReader.TryParseDouble(token, out var number)) return number;

        return null;
    }

    private static Object? ReadDoubleCell(ref TdJsonReader reader, TdDataType type)
    {
        if (reader.PeekByte() == (Byte)'"')
        {
            if (!reader.ReadString(out var text) || text == null) return null;

            var number = Convert.ToDouble(text, CultureInfo.InvariantCulture);
                return type == TdDataType.Float ? (Object)(Single)number : number;
        }
        if (!reader.TryReadNumberRange(out var start, out var length)) return ReadGeneric(ref reader);

        var token = reader.Slice(start, length);
        if (!TdJsonReader.TryParseDouble(token, out var value))
        {
            if (!TdJsonReader.TryParseInt64(token, out var integer)) return null;

            value = integer;
        }

        return type == TdDataType.Float ? (Object)(Single)value : value;
    }

    private static Object? ReadTimestampCell(ref TdJsonReader reader)
    {
        if (reader.PeekByte() == (Byte)'"')
        {
            if (!reader.TryReadStringRange(out var start, out var length))
            {
                reader.SkipValue();
                return null;
            }

            var token = reader.Slice(start, length);
            if (TryParseTimestamp(token, out var time)) return ToLocal(time);

            var text = reader.DecodeString(start, length);
            if (text != null && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)) return ToLocal(parsed);

            return DateTime.MinValue;
        }

        if (reader.TryReadNumberRange(out var numberStart, out var numberLength))
        {
            var numberToken = reader.Slice(numberStart, numberLength);
            if (TdJsonReader.TryParseInt64(numberToken, out var milliseconds))
            {
                var utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(milliseconds);
                return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
            }
            if (TdJsonReader.TryParseDouble(numberToken, out var number))
            {
                var utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(number);
                return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
            }

            return null;
        }

        var generic = ReadGeneric(ref reader);
        return generic == null ? null : ToDateTime(generic);
    }

    private static Object? ReadDecimalCell(ref TdJsonReader reader)
    {
        if (reader.PeekByte() == (Byte)'"')
        {
            if (!reader.ReadString(out var text) || text == null) return null;

            return Decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var decimalValue) ? decimalValue : text;
        }

        if (reader.TryReadNumberRange(out var start, out var length))
        {
            var text = Encoding.ASCII.GetString(reader.Data, reader.DataOffset + start, length);

            return Decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var decimalValue) ? decimalValue : text;
        }

        return ReadGeneric(ref reader);
    }

    private static Object? ReadGeneric(ref TdJsonReader reader)
    {
        if (reader.TryReadNull()) return null;

        var ch = reader.PeekByte();
        if (ch == (Byte)'"') return reader.ReadString(out var text) ? text : null;
        if (ch == (Byte)'{' || ch == (Byte)'[')
        {
            reader.SkipValue();
            return null;
        }
        if (reader.MatchLiteral("true"u8)) return true;
        if (reader.MatchLiteral("false"u8)) return false;

        if (reader.TryReadNumberRange(out var start, out var length))
        {
            var token = reader.Slice(start, length);
            if (TdJsonReader.ContainsFraction(token)) return TdJsonReader.TryParseDouble(token, out var number) ? number : null;
            if (TdJsonReader.TryParseInt64(token, out var integer)) return integer;
            if (TdJsonReader.TryParseUInt64(token, out var unsigned)) return unsigned;

            return null;
        }

        reader.SkipValue();
        return null;
    }

    private static Boolean TryParseTimestamp(ReadOnlySpan<Byte> token, out DateTime value)
    {
        value = default;
        if (token.Length < 19) return false;
        if (token[4] != (Byte)'-' || token[7] != (Byte)'-' || token[10] != (Byte)'T' || token[13] != (Byte)':' || token[16] != (Byte)':') return false;

        if (!TryParseDigits(token, 0, 4, out var year) ||
            !TryParseDigits(token, 5, 2, out var month) ||
            !TryParseDigits(token, 8, 2, out var day) ||
            !TryParseDigits(token, 11, 2, out var hour) ||
            !TryParseDigits(token, 14, 2, out var minute) ||
            !TryParseDigits(token, 17, 2, out var second)) return false;

        var index = 19;
        var fraction = 0L;
        if (index < token.Length && token[index] == (Byte)'.')
        {
            index++;
            var digits = 0;
            while (index < token.Length && token[index] >= (Byte)'0' && token[index] <= (Byte)'9')
            {
                if (digits < 7) fraction = fraction * 10 + (token[index] - (Byte)'0');
                digits++;
                index++;
            }
            if (digits == 0) return false;
            while (digits < 7)
            {
                fraction *= 10;
                digits++;
            }
        }

        var utc = false;
        var hasOffset = false;
        var offset = TimeSpan.Zero;
        if (index < token.Length)
        {
            if (token[index] == (Byte)'Z' || token[index] == (Byte)'z')
            {
                utc = true;
                index++;
            }
            else if (token[index] == (Byte)'+' || token[index] == (Byte)'-')
            {
                var sign = token[index] == (Byte)'-' ? -1 : 1;
                index++;
                if (index + 5 > token.Length || token[index + 2] != (Byte)':') return false;
                if (!TryParseDigits(token, index, 2, out var offsetHour) || !TryParseDigits(token, index + 3, 2, out var offsetMinute)) return false;

                offset = new TimeSpan(sign * offsetHour, sign * offsetMinute, 0);
                hasOffset = true;
                index += 5;
            }
            else
            {
                return false;
            }
        }
        if (index != token.Length) return false;

        try
        {
            var time = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Unspecified).AddTicks(fraction);
            if (hasOffset) time = new DateTimeOffset(time, offset).UtcDateTime;
            else if (utc) time = DateTime.SpecifyKind(time, DateTimeKind.Utc);

            value = time;
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }

    private static Boolean TryParseDigits(ReadOnlySpan<Byte> token, Int32 start, Int32 count, out Int32 value)
    {
        value = 0;
        if (start < 0 || start + count > token.Length) return false;

        for (var i = 0; i < count; i++)
        {
            var ch = token[start + i];
            if (ch < (Byte)'0' || ch > (Byte)'9') return false;

            value = value * 10 + (ch - (Byte)'0');
        }

        return true;
    }

    private static DateTime ToDateTime(Object value)
    {
        if (value is DateTime dt) return ToLocal(dt);
        if (value is DateTimeOffset dto) return TimeZoneInfo.ConvertTime(dto, TimeZoneInfo.Local).DateTime;
        if (value is Int64 or Int32)
        {
            var milliseconds = Convert.ToInt64(value, CultureInfo.InvariantCulture);
            var utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(milliseconds);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
        }

        if (DateTime.TryParse(value + "", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var result)) return ToLocal(result);

        return DateTime.MinValue;
    }

    /// <summary>REST 默认返回 UTC 时间（小写 z 结尾），统一转换为本地时间，与 WebSocket 行为一致</summary>
    private static DateTime ToLocal(DateTime time) => time.Kind == DateTimeKind.Utc ? TimeZoneInfo.ConvertTimeFromUtc(time, TimeZoneInfo.Local) : time;

    private static Byte[] FromHex(Byte[]? hex)
    {
        if (hex == null || hex.Length == 0) return [];

        var start = 0;
        var end = hex.Length;
        while (start < end && IsWhiteSpace(hex[start])) start++;
        while (end > start && IsWhiteSpace(hex[end - 1])) end--;
        if (end - start >= 2 && hex[start] == (Byte)'0' && (hex[start + 1] == (Byte)'x' || hex[start + 1] == (Byte)'X')) start += 2;
        if (((end - start) & 1) != 0) return [];

        var buffer = new Byte[(end - start) / 2];
        for (var i = 0; i < buffer.Length; i++)
        {
            var high = TdJsonReader.HexValue(hex[start + i * 2]);
            var low = TdJsonReader.HexValue(hex[start + i * 2 + 1]);
            if (high < 0 || low < 0) return [];

            buffer[i] = (Byte)((high << 4) | low);
        }

        return buffer;
    }

    private static Boolean IsWhiteSpace(Byte ch) => ch == (Byte)' ' || ch == (Byte)'\t' || ch == (Byte)'\r' || ch == (Byte)'\n';

    private static Int64 ToInt64(Object? value)
    {
        if (value == null) return 0;

        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static String Preview(Byte[] body)
    {
        var length = Math.Min(body.Length, 256);

        return Encoding.UTF8.GetString(body, 0, length);
    }
}
