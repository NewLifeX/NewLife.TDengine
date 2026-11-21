using System.Globalization;
using System.Text;
using NewLife.Collections;

namespace NewLife.TDengine;

/// <summary>轻量 JSON 读取器（UTF-8 字节级）</summary>
/// <remarks>
/// 只为 TDengine 协议报文设计：直接扫描 UTF-8 字节，键名不分配字符串，数值直接累加，
/// 未知字段整体跳过；字符串仅在需要返回时解码。报文非法时各方法返回 <c>false</c>，不抛异常。
/// </remarks>
internal ref struct TdJsonReader
{
    #region 字段
    private readonly Byte[] _data;
    private readonly Int32 _offset;
    private readonly Int32 _length;
    private Int32 _index;
    private Int32 _keyStart;
    private Int32 _keyLength;
    private Boolean _keyHasEscape;
    private Boolean _closed;
    #endregion

    #region 构造
    /// <summary>用完整缓冲区实例化</summary>
    /// <param name="data">UTF-8 报文</param>
    public TdJsonReader(Byte[] data) : this(data, 0, data?.Length ?? 0) { }

    /// <summary>用缓冲区片段实例化</summary>
    /// <param name="data">缓冲区</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="length">片段长度</param>
    public TdJsonReader(Byte[] data, Int32 offset, Int32 length)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        if (offset < 0 || offset > data.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        if (length < 0 || offset + length > data.Length) throw new ArgumentOutOfRangeException(nameof(length));

        _offset = offset;
        _length = length;
        _index = 0;
        _keyStart = 0;
        _keyLength = 0;
        _keyHasEscape = false;
        _closed = false;
    }
    #endregion

    #region 属性
    /// <summary>底层缓冲区</summary>
    public Byte[] Data => _data;

    /// <summary>缓冲区起始偏移</summary>
    public Int32 DataOffset => _offset;

    /// <summary>当前位置（相对起始偏移）</summary>
    public Int32 Position => _index;

    /// <summary>顶层对象是否已经读到结束花括号</summary>
    public Boolean IsClosed => _closed;

    /// <summary>截取报文片段</summary>
    /// <param name="start">相对起始偏移</param>
    /// <param name="length">长度</param>
    /// <returns></returns>
    public ReadOnlySpan<Byte> Slice(Int32 start, Int32 length) => new(_data, _offset + start, length);

    /// <summary>查看当前字节（跳过空白）</summary>
    /// <returns>报文结束时返回 0</returns>
    public Byte PeekByte()
    {
        SkipWhiteSpace();
        return _index < _length ? _data[_offset + _index] : (Byte)0;
    }
    #endregion

    #region 结构
    /// <summary>进入对象。当前字符不是 <c>{</c> 时返回 <c>false</c></summary>
    /// <returns></returns>
    public Boolean BeginObject()
    {
        SkipWhiteSpace();
        if (_index >= _length || _data[_offset + _index] != (Byte)'{') return false;

        _index++;
        return true;
    }

    /// <summary>进入数组。当前字符不是 <c>[</c> 时返回 <c>false</c></summary>
    /// <returns></returns>
    public Boolean BeginArray()
    {
        SkipWhiteSpace();
        if (_index >= _length || _data[_offset + _index] != (Byte)'[') return false;

        _index++;
        return true;
    }

    /// <summary>读取下一个字段名。对象结束或报文异常时返回 <c>false</c></summary>
    /// <returns></returns>
    public Boolean TryReadProperty()
    {
        _keyStart = 0;
        _keyLength = 0;
        _keyHasEscape = false;

        SkipWhiteSpace();
        if (_index >= _length) return false;

        var ch = _data[_offset + _index];
        if (ch == (Byte)'}')
        {
            _index++;
            _closed = true;
            return false;
        }
        if (ch == (Byte)',')
        {
            _index++;
            SkipWhiteSpace();
        }
        if (_index >= _length || _data[_offset + _index] != (Byte)'"') return false;
        if (!ScanStringContent(out _keyStart, out _keyLength, out _keyHasEscape)) return false;

        SkipWhiteSpace();
        if (_index < _length && _data[_offset + _index] == (Byte)':') _index++;

        return true;
    }

    /// <summary>当前字段名是否与指定名称相同（ASCII 忽略大小写）</summary>
    /// <param name="name">期望名称</param>
    /// <returns></returns>
    public Boolean PropertyNameEquals(ReadOnlySpan<Byte> name)
    {
        if (!_keyHasEscape)
        {
            var key = new ReadOnlySpan<Byte>(_data, _offset + _keyStart, _keyLength);
            return EqualsIgnoreCaseAscii(key, name);
        }

        var text = DecodeString(_keyStart, _keyLength);
        if (text == null || text.Length != name.Length) return false;

        for (var i = 0; i < text.Length; i++)
        {
            var a = text[i];
            var b = (Char)name[i];
            if (a == b) continue;
            if (a >= 'A' && a <= 'Z') a = (Char)(a + 32);
            if (b >= 'A' && b <= 'Z') b = (Char)(b + 32);
            if (a != b) return false;
        }

        return true;
    }

    /// <summary>读取数组中的下一个元素。数组结束或报文异常时返回 <c>false</c></summary>
    /// <returns></returns>
    public Boolean TryReadNextArrayItem()
    {
        SkipWhiteSpace();
        if (_index >= _length) return false;

        var ch = _data[_offset + _index];
        if (ch == (Byte)']')
        {
            _index++;
            return false;
        }
        if (ch == (Byte)',')
        {
            _index++;
            SkipWhiteSpace();
        }
        if (_index >= _length) return false;
        if (_data[_offset + _index] == (Byte)']')
        {
            _index++;
            return false;
        }

        return true;
    }

    /// <summary>读取一个值并记录其范围；数组同时返回顶层元素个数</summary>
    /// <param name="start">值起始位置（相对起始偏移）</param>
    /// <param name="end">值结束位置（不含）</param>
    /// <param name="arrayCount">值为数组时的顶层元素个数，其他类型为 0</param>
    /// <returns></returns>
    public Boolean TryReadValueRange(out Int32 start, out Int32 end, out Int32 arrayCount)
    {
        start = 0;
        end = 0;
        arrayCount = 0;

        SkipWhiteSpace();
        if (_index >= _length) return false;

        start = _index;
        if (_data[_offset + _index] == (Byte)'[')
        {
            _index++;
            SkipWhiteSpace();
            if (_index < _length && _data[_offset + _index] == (Byte)']')
            {
                _index++;
                end = _index;
                return true;
            }

            while (_index < _length)
            {
                SkipValue();
                arrayCount++;

                SkipWhiteSpace();
                if (_index >= _length) break;

                var ch = _data[_offset + _index];
                if (ch == (Byte)',')
                {
                    _index++;
                    SkipWhiteSpace();
                    continue;
                }
                if (ch == (Byte)']')
                {
                    _index++;
                    break;
                }
                break;
            }

            end = _index;
            return true;
        }

        SkipValue();
        end = _index;
        return true;
    }
    #endregion

    #region 取值
    /// <summary>读取 64 位整数。兼容被引号包裹的写法</summary>
    /// <param name="value">数值</param>
    /// <returns></returns>
    public Boolean ReadInt64(out Int64 value)
    {
        value = 0;
        SkipWhiteSpace();
        if (_index < _length && _data[_offset + _index] == (Byte)'"')
        {
            if (!ReadString(out var text) || text == null) return false;

            return Int64.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
        if (!TryScanNumber(out var start, out var length)) return false;

        return TryParseInt64(Slice(start, length), out value);
    }

    /// <summary>读取 32 位整数</summary>
    /// <param name="value">数值</param>
    /// <returns></returns>
    public Boolean ReadInt32(out Int32 value)
    {
        if (!ReadInt64(out var number))
        {
            value = 0;
            return false;
        }

        value = (Int32)number;
        return true;
    }

    /// <summary>读取无符号 64 位整数</summary>
    /// <param name="value">数值</param>
    /// <returns></returns>
    public Boolean ReadUInt64(out UInt64 value)
    {
        value = 0;
        SkipWhiteSpace();
        if (_index < _length && _data[_offset + _index] == (Byte)'"')
        {
            if (!ReadString(out var text) || text == null) return false;

            return UInt64.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }
        if (!TryScanNumber(out var start, out var length)) return false;

        return TryParseUInt64(Slice(start, length), out value);
    }

    /// <summary>读取双精度浮点数。兼容被引号包裹的写法</summary>
    /// <param name="value">数值</param>
    /// <returns></returns>
    public Boolean ReadDouble(out Double value)
    {
        value = 0;
        SkipWhiteSpace();
        if (_index < _length && _data[_offset + _index] == (Byte)'"')
        {
            if (!ReadString(out var text) || text == null) return false;

            return Double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }
        if (!TryScanNumber(out var start, out var length)) return false;

        return TryParseDouble(Slice(start, length), out value);
    }

    /// <summary>读取布尔值。兼容 <c>true/false</c>、<c>1/0</c> 与带引号写法</summary>
    /// <param name="value">布尔值</param>
    /// <returns></returns>
    public Boolean ReadBoolean(out Boolean value)
    {
        SkipWhiteSpace();
        if (_index < _length && _data[_offset + _index] == (Byte)'"')
        {
            if (!ReadString(out var text))
            {
                value = false;
                return false;
            }

            value = String.Equals(text, "true", StringComparison.OrdinalIgnoreCase) || text == "1";
            return true;
        }
        if (MatchLiteral("true"u8))
        {
            value = true;
            return true;
        }
        if (MatchLiteral("false"u8))
        {
            value = false;
            return true;
        }
        if (ReadInt64(out var number))
        {
            value = number != 0;
            return true;
        }

        value = false;
        return false;
    }

    /// <summary>读取字符串值。值不是字符串时跳过并返回 <c>false</c></summary>
    /// <param name="value">字符串值</param>
    /// <returns></returns>
    public Boolean ReadString(out String? value)
    {
        value = null;
        SkipWhiteSpace();
        if (_index < _length && _data[_offset + _index] == (Byte)'"')
        {
            if (!ScanStringContent(out var start, out var length, out _)) return false;

            value = DecodeString(start, length);
            return true;
        }

        SkipValue();
        return false;
    }

    /// <summary>读取字符串并按 UTF-8 解码为字节。值不是字符串时跳过并返回 <c>false</c></summary>
    /// <param name="value">字节值</param>
    /// <returns></returns>
    public Boolean ReadStringBytes(out Byte[]? value)
    {
        value = null;
        SkipWhiteSpace();
        if (_index >= _length || _data[_offset + _index] != (Byte)'"')
        {
            SkipValue();
            return false;
        }
        if (!ScanStringContent(out var start, out var length, out var escaped)) return false;

        if (!escaped)
        {
            value = length > 0 ? new Byte[length] : [];
            if (length > 0) Buffer.BlockCopy(_data, _offset + start, value, 0, length);
        }
        else
        {
            var text = DecodeString(start, length);
            if (text != null) value = Encoding.UTF8.GetBytes(text);
        }

        return true;
    }

    /// <summary>读取当前字符串 token 的原始范围（含转义字符）</summary>
    /// <param name="start">内容起始位置（相对起始偏移）</param>
    /// <param name="length">内容长度</param>
    /// <returns></returns>
    public Boolean TryReadStringRange(out Int32 start, out Int32 length)
    {
        start = 0;
        length = 0;
        SkipWhiteSpace();
        if (_index >= _length || _data[_offset + _index] != (Byte)'"') return false;

        return ScanStringContent(out start, out length, out _);
    }

    /// <summary>读取数值 token 的原始范围，不解析</summary>
    /// <param name="start">起始位置（相对起始偏移）</param>
    /// <param name="length">长度</param>
    /// <returns></returns>
    public Boolean TryReadNumberRange(out Int32 start, out Int32 length)
    {
        start = 0;
        length = 0;
        return TryScanNumber(out start, out length);
    }

    /// <summary>读取数值数组并追加到列表</summary>
    /// <param name="values">目标列表</param>
    /// <returns>实际元素个数</returns>
    public Int32 ReadInt32List(IList<Int32> values)
    {
        if (values == null) throw new ArgumentNullException(nameof(values));

        if (!BeginArray())
        {
            SkipValue();
            return 0;
        }

        var count = 0;
        while (TryReadNextArrayItem())
        {
            if (ReadInt32(out var number)) values.Add(number);
            else SkipValue();
            count++;
        }

        return count;
    }

    /// <summary>读取字符串数组并追加到列表</summary>
    /// <param name="values">目标列表</param>
    /// <returns>实际元素个数</returns>
    public Int32 ReadStringList(IList<String?> values)
    {
        if (values == null) throw new ArgumentNullException(nameof(values));

        if (!BeginArray())
        {
            SkipValue();
            return 0;
        }

        var count = 0;
        while (TryReadNextArrayItem())
        {
            if (ReadString(out var text)) values.Add(text);
            else values.Add(null);
            count++;
        }

        return count;
    }

    /// <summary>跳过一个值</summary>
    public void SkipValue()
    {
        SkipWhiteSpace();
        if (_index >= _length) return;

        switch (_data[_offset + _index])
        {
            case (Byte)'{':
            case (Byte)'[':
                SkipContainer();
                break;
            case (Byte)'"':
                ScanStringContent(out _, out _, out _);
                break;
            default:
                SkipLiteral();
                break;
        }
    }

    /// <summary>尝试读取 null</summary>
    /// <returns>当前值是 null 时返回 <c>true</c></returns>
    public Boolean TryReadNull()
    {
        SkipWhiteSpace();
        if (_index + 4 > _length) return false;
        if (_data[_offset + _index] != (Byte)'n' ||
            _data[_offset + _index + 1] != (Byte)'u' ||
            _data[_offset + _index + 2] != (Byte)'l' ||
            _data[_offset + _index + 3] != (Byte)'l') return false;

        var end = _index + 4;
        if (end < _length && !IsDelimiter(_data[_offset + end])) return false;

        _index = end;
        return true;
    }

    /// <summary>匹配字面量（ASCII 忽略大小写），并要求后面是分隔符</summary>
    /// <param name="literal">小写字面量</param>
    /// <returns></returns>
    public Boolean MatchLiteral(ReadOnlySpan<Byte> literal)
    {
        if (_index + literal.Length > _length) return false;

        for (var i = 0; i < literal.Length; i++)
        {
            var ch = _data[_offset + _index + i];
            if (ch >= (Byte)'A' && ch <= (Byte)'Z') ch = (Byte)(ch + 32);
            if (ch != literal[i]) return false;
        }

        var end = _index + literal.Length;
        if (end < _length && !IsDelimiter(_data[_offset + end])) return false;

        _index = end;
        return true;
    }
    #endregion

    #region 字符串
    /// <summary>解码指定范围内的 JSON 字符串内容（不含首尾引号）</summary>
    /// <param name="start">内容起始位置（相对起始偏移）</param>
    /// <param name="length">内容长度</param>
    /// <returns></returns>
    public String? DecodeString(Int32 start, Int32 length)
    {
        var end = start + length;
        if (start < 0 || end > _length) return null;

        var escaped = false;
        for (var i = start; i < end; i++)
        {
            if (_data[_offset + i] == (Byte)'\\')
            {
                escaped = true;
                break;
            }
        }
        if (!escaped) return Encoding.UTF8.GetString(_data, _offset + start, length);

        var builder = Pool.StringBuilder.Get();
        var runStart = start;
        for (var i = start; i < end; i++)
        {
            if (_data[_offset + i] != (Byte)'\\') continue;

            if (i > runStart) builder.Append(Encoding.UTF8.GetString(_data, _offset + runStart, i - runStart));

            i++;
            if (i >= end) break;

            var esc = _data[_offset + i];
            switch (esc)
            {
                case (Byte)'"': builder.Append('"'); break;
                case (Byte)'\\': builder.Append('\\'); break;
                case (Byte)'/': builder.Append('/'); break;
                case (Byte)'b': builder.Append('\b'); break;
                case (Byte)'f': builder.Append('\f'); break;
                case (Byte)'n': builder.Append('\n'); break;
                case (Byte)'r': builder.Append('\r'); break;
                case (Byte)'t': builder.Append('\t'); break;
                case (Byte)'u':
                    if (i + 4 < end && TryParseHex4(i + 1, out var code))
                    {
                        builder.Append((Char)code);
                        i += 4;
                    }
                    break;
                default: builder.Append((Char)esc); break;
            }
            runStart = i + 1;
        }
        if (runStart < end) builder.Append(Encoding.UTF8.GetString(_data, _offset + runStart, end - runStart));

        var result = builder.ToString();
        Pool.StringBuilder.Return(builder);
        return result;
    }

    private Boolean ScanStringContent(out Int32 start, out Int32 length, out Boolean escaped)
    {
        start = 0;
        length = 0;
        escaped = false;

        if (_index >= _length || _data[_offset + _index] != (Byte)'"') return false;

        _index++;
        start = _index;
        while (_index < _length)
        {
            var ch = _data[_offset + _index];
            if (ch == (Byte)'"')
            {
                length = _index - start;
                _index++;
                return true;
            }
            if (ch == (Byte)'\\')
            {
                escaped = true;
                _index += 2;
                continue;
            }
            _index++;
        }

        return false;
    }

    private Boolean TryParseHex4(Int32 index, out Int32 value)
    {
        value = 0;
        for (var i = 0; i < 4; i++)
        {
            var digit = HexValue(_data[_offset + index + i]);
            if (digit < 0) return false;

            value = (value << 4) | digit;
        }

        return true;
    }
    #endregion

    #region 数值
    private Boolean TryScanNumber(out Int32 start, out Int32 length)
    {
        start = 0;
        length = 0;

        SkipWhiteSpace();
        if (_index >= _length) return false;

        start = _index;
        var ch = _data[_offset + _index];
        if (ch == (Byte)'-' || ch == (Byte)'+') _index++;

        var digits = false;
        while (_index < _length)
        {
            ch = _data[_offset + _index];
            if (ch < (Byte)'0' || ch > (Byte)'9') break;

            digits = true;
            _index++;
        }
        if (!digits)
        {
            _index = start;
            return false;
        }

        if (_index < _length && _data[_offset + _index] == (Byte)'.')
        {
            _index++;
            while (_index < _length)
            {
                ch = _data[_offset + _index];
                if (ch < (Byte)'0' || ch > (Byte)'9') break;

                _index++;
            }
        }

        if (_index < _length && (_data[_offset + _index] == (Byte)'e' || _data[_offset + _index] == (Byte)'E'))
        {
            _index++;
            if (_index < _length && (_data[_offset + _index] == (Byte)'-' || _data[_offset + _index] == (Byte)'+')) _index++;

            while (_index < _length)
            {
                ch = _data[_offset + _index];
                if (ch < (Byte)'0' || ch > (Byte)'9') break;

                _index++;
            }
        }

        length = _index - start;
        return true;
    }

    internal static Boolean ContainsFraction(ReadOnlySpan<Byte> token)
    {
        foreach (var ch in token)
        {
            if (ch == (Byte)'.' || ch == (Byte)'e' || ch == (Byte)'E') return true;
        }

        return false;
    }

    internal static Boolean TryParseInt64(ReadOnlySpan<Byte> token, out Int64 value)
    {
        value = 0;
        if (token.IsEmpty) return false;

        if (ContainsFraction(token))
        {
            if (!TryParseDouble(token, out var number) || Double.IsNaN(number) || Double.IsInfinity(number)) return false;
            if (number < Int64.MinValue || number > Int64.MaxValue) return false;

            value = (Int64)Math.Round(number);
            return true;
        }

        var negative = false;
        var index = 0;
        if (token[index] == (Byte)'-')
        {
            negative = true;
            index++;
        }
        else if (token[index] == (Byte)'+')
        {
            index++;
        }
        if (index >= token.Length) return false;

        var number2 = 0UL;
        for (; index < token.Length; index++)
        {
            var ch = token[index];
            if (ch < (Byte)'0' || ch > (Byte)'9') return false;

            var digit = (UInt64)(ch - (Byte)'0');
            if (number2 > (UInt64.MaxValue - digit) / 10) return false;

            number2 = number2 * 10 + digit;
        }

        if (negative)
        {
            if (number2 > 9223372036854775808UL) return false;

            value = number2 == 9223372036854775808UL ? Int64.MinValue : -(Int64)number2;
        }
        else
        {
            if (number2 > Int64.MaxValue) return false;

            value = (Int64)number2;
        }

        return true;
    }

    internal static Boolean TryParseUInt64(ReadOnlySpan<Byte> token, out UInt64 value)
    {
        value = 0;
        if (token.IsEmpty) return false;

        if (ContainsFraction(token))
        {
            if (!TryParseDouble(token, out var number) || Double.IsNaN(number) || Double.IsInfinity(number)) return false;
            if (number < 0 || number > UInt64.MaxValue) return false;

            value = (UInt64)Math.Round(number);
            return true;
        }

        var negative = false;
        var index = 0;
        if (token[index] == (Byte)'-')
        {
            negative = true;
            index++;
        }
        else if (token[index] == (Byte)'+')
        {
            index++;
        }
        if (index >= token.Length) return false;

        var number2 = 0UL;
        for (; index < token.Length; index++)
        {
            var ch = token[index];
            if (ch < (Byte)'0' || ch > (Byte)'9') return false;

            var digit = (UInt64)(ch - (Byte)'0');
            if (number2 > (UInt64.MaxValue - digit) / 10) return false;

            number2 = number2 * 10 + digit;
        }

        value = negative ? unchecked((UInt64)(-(Int64)number2)) : number2;
        return true;
    }

    internal static Boolean TryParseDouble(ReadOnlySpan<Byte> token, out Double value)
    {
        value = 0;
        if (token.IsEmpty) return false;

        var index = 0;
        var negative = false;
        if (token[index] == (Byte)'-')
        {
            negative = true;
            index++;
        }
        else if (token[index] == (Byte)'+')
        {
            index++;
        }

        var mantissa = 0d;
        var any = false;
        while (index < token.Length)
        {
            var ch = token[index];
            if (ch < (Byte)'0' || ch > (Byte)'9') break;

            mantissa = mantissa * 10 + (ch - (Byte)'0');
            index++;
            any = true;
        }
        if (index < token.Length && token[index] == (Byte)'.')
        {
            index++;
            var scale = 0.1;
            while (index < token.Length)
            {
                var ch = token[index];
                if (ch < (Byte)'0' || ch > (Byte)'9') break;

                mantissa += (ch - (Byte)'0') * scale;
                scale *= 0.1;
                index++;
                any = true;
            }
        }
        if (!any) return false;

        var exponent = 0;
        if (index < token.Length && (token[index] == (Byte)'e' || token[index] == (Byte)'E'))
        {
            index++;
            var exponentNegative = false;
            if (index < token.Length && (token[index] == (Byte)'-' || token[index] == (Byte)'+'))
            {
                exponentNegative = token[index] == (Byte)'-';
                index++;
            }

            var exponentAny = false;
            while (index < token.Length)
            {
                var ch = token[index];
                if (ch < (Byte)'0' || ch > (Byte)'9') break;

                if (exponent < 1000) exponent = exponent * 10 + (ch - (Byte)'0');
                index++;
                exponentAny = true;
            }
            if (!exponentAny) return false;
            if (exponentNegative) exponent = -exponent;
        }
        if (index != token.Length) return false;

        value = mantissa;
        if (exponent != 0) value *= Math.Pow(10, exponent);
        if (negative) value = -value;

        return true;
    }
    #endregion

    #region 辅助
    private void SkipContainer()
    {
        var depth = 0;
        while (_index < _length)
        {
            var ch = _data[_offset + _index];
            if (ch == (Byte)'"')
            {
                ScanStringContent(out _, out _, out _);
                continue;
            }

            _index++;
            if (ch == (Byte)'{')
            {
                depth++;
            }
            else if (ch == (Byte)'}')
            {
                depth--;
                if (depth <= 0) return;
            }
            else if (ch == (Byte)'[')
            {
                depth++;
            }
            else if (ch == (Byte)']')
            {
                depth--;
                if (depth <= 0) return;
            }
        }
    }

    private void SkipLiteral()
    {
        var start = _index;
        while (_index < _length)
        {
            var ch = _data[_offset + _index];
            if (ch == (Byte)',' || ch == (Byte)'}' || ch == (Byte)']' || ch == (Byte)' ' || ch == (Byte)'\r' || ch == (Byte)'\n' || ch == (Byte)'\t') break;

            _index++;
        }

        // 容错：遇到非法分隔符时至少前进一个字节，避免调用方死循环
        if (_index == start && _index < _length) _index++;
    }

    private void SkipWhiteSpace()
    {
        while (_index < _length)
        {
            var ch = _data[_offset + _index];
            if (ch != (Byte)' ' && ch != (Byte)'\t' && ch != (Byte)'\r' && ch != (Byte)'\n') return;

            _index++;
        }
    }

    internal static Boolean IsDelimiter(Byte ch) => ch == (Byte)',' || ch == (Byte)'}' || ch == (Byte)']' || ch == (Byte)' ' || ch == (Byte)'\r' || ch == (Byte)'\n' || ch == (Byte)'\t';

    internal static Int32 HexValue(Byte ch)
    {
        if (ch >= (Byte)'0' && ch <= (Byte)'9') return ch - (Byte)'0';
        if (ch >= (Byte)'a' && ch <= (Byte)'f') return ch - (Byte)'a' + 10;
        if (ch >= (Byte)'A' && ch <= (Byte)'F') return ch - (Byte)'A' + 10;

        return -1;
    }

    private static Boolean EqualsIgnoreCaseAscii(ReadOnlySpan<Byte> left, ReadOnlySpan<Byte> right)
    {
        if (left.Length != right.Length) return false;

        for (var i = 0; i < left.Length; i++)
        {
            var a = left[i];
            var b = right[i];
            if (a == b) continue;
            if (a >= (Byte)'A' && a <= (Byte)'Z') a = (Byte)(a + 32);
            if (b >= (Byte)'A' && b <= (Byte)'Z') b = (Byte)(b + 32);
            if (a != b) return false;
        }

        return true;
    }
    #endregion
}
