using NewLife.TDengine;
using NewLife.TDengine.WebSocket;

namespace UnitTest;

/// <summary>WebSocket 二进制块解析测试</summary>
public class WsBlockReaderTests
{
    [Fact]
    public void ReadIntColumn()
    {
        var block = BuildIntBlock(2, 10, 20, 0x00);
        var reader = new WsBlockReader(block, new[] { TdColumn.Create("v", TdDataType.Int, 4) }, 0);

        Assert.Equal(2, reader.Rows);
        var rows = reader.ReadAll();
        Assert.Equal(10, rows[0][0]);
        Assert.Equal(20, rows[1][0]);
    }

    [Fact]
    public void ReadNullBitmap()
    {
        var block = BuildIntBlock(2, 10, 20, 0x80);
        var reader = new WsBlockReader(block, new[] { TdColumn.Create("v", TdDataType.Int, 4) }, 0);

        var rows = reader.ReadAll();
        Assert.Null(rows[0][0]);
        Assert.Equal(20, rows[1][0]);
    }

    [Fact]
    public void ReadVarBinaryColumn()
    {
        var block = BuildStringBlock("abc", "de");
        var reader = new WsBlockReader(block, new[] { TdColumn.Create("s", TdDataType.Binary, 16) }, 0);

        var rows = reader.ReadAll();
        Assert.Equal("abc", System.Text.Encoding.UTF8.GetString((Byte[])rows[0][0]!));
        Assert.Equal("de", System.Text.Encoding.UTF8.GetString((Byte[])rows[1][0]!));
    }

    [Fact]
    [System.ComponentModel.DisplayName("NCHAR 解码：尾部零填充按码点截断")]
    public void DecodeNCharTrimsPadding()
    {
        var bytes = BuildUtf32("dev42", 16);

        Assert.Equal("dev42", WsBlockReader.DecodeNChar(bytes, 0, bytes.Length));
    }

    [Fact]
    [System.ComponentModel.DisplayName("NCHAR 解码：BMP 以外的码点展开成代理对")]
    public void DecodeNCharWideCodePoint()
    {
        // U+1F600 需要两个 UTF-16 码元，直接按双字节拷贝会截断
        var text = "a\U0001F600b";
        var bytes = new Byte[text.Length * 4];
        System.Text.Encoding.UTF32.GetBytes(text, 0, text.Length, bytes, 0);

        Assert.Equal("a\U0001F600b", WsBlockReader.DecodeNChar(bytes, 0, bytes.Length));
    }

    [Fact]
    [System.ComponentModel.DisplayName("NCHAR 解码：空内容与非 4 字节对齐回退 UTF8")]
    public void DecodeNCharEdgeCases()
    {
        Assert.Equal(String.Empty, WsBlockReader.DecodeNChar([], 0, 0));

        // 只有零填充时解码为空串
        var padded = BuildUtf32("x", 4);
        Assert.Equal(String.Empty, WsBlockReader.DecodeNChar(padded, 4, 12));
        Assert.Equal("x", WsBlockReader.DecodeNChar(padded, 0, padded.Length));

        var utf8 = System.Text.Encoding.UTF8.GetBytes("ab\0");
        Assert.Equal("ab", WsBlockReader.DecodeNChar(utf8, 0, utf8.Length));
    }

    [Fact]
    public void ReadMultipleFixedColumns()
    {
        var block = BuildTwoFixedColumns();
        var reader = new WsBlockReader(block, new[]
        {
            TdColumn.Create("i", TdDataType.Int, 4),
            TdColumn.Create("b", TdDataType.BigInt, 8),
        }, 0);

        var rows = reader.ReadAll();
        Assert.Equal(10, rows[0][0]);
        Assert.Equal(100L, rows[0][1]);
        Assert.Equal(20, rows[1][0]);
        Assert.Equal(200L, rows[1][1]);
    }

    [Fact]
    public void ReadMultipleVariableColumns()
    {
        var block = BuildTwoVariableColumns();
        var reader = new WsBlockReader(block, new[]
        {
            TdColumn.Create("s", TdDataType.Binary, 16),
            TdColumn.Create("n", TdDataType.NChar, 16),
        }, 0);

        var rows = reader.ReadAll();
        Assert.Equal("abc", System.Text.Encoding.UTF8.GetString((Byte[])rows[0][0]!));
        Assert.Equal("de", System.Text.Encoding.UTF8.GetString((Byte[])rows[1][0]!));
        Assert.Equal("abcd", rows[0][1]);
        Assert.Equal("x", rows[1][1]);
    }

    [Fact]
    [System.ComponentModel.DisplayName("带前缀的消息缓冲按偏移解析，避免整块复制")]
    public void ReadWithOffset()
    {
        var block = BuildIntBlock(2, 10, 20, 0x00);

        // fetch_block 二进制响应：16 字节前缀 + raw block
        var message = new Byte[16 + block.Length];
        TdBinary.WriteUInt64LE(message, 0, 1000);
        TdBinary.WriteUInt64LE(message, 8, 1);
        Buffer.BlockCopy(block, 0, message, 16, block.Length);

        Assert.Equal(2, WsBlockReader.PeekRows(message, 16));

        var reader = new WsBlockReader(message, 16, message.Length, new[] { TdColumn.Create("v", TdDataType.Int, 4) }, 0);
        var rows = reader.ReadAll();

        Assert.Equal(2, rows.Length);
        Assert.Equal(10, rows[0][0]);
        Assert.Equal(20, rows[1][0]);
    }

    [Fact]
    [System.ComponentModel.DisplayName("目标数组按偏移批量写入")]
    public void ReadAllIntoDestination()
    {
        var first = new WsBlockReader(BuildIntBlock(2, 1, 2, 0x00), new[] { TdColumn.Create("v", TdDataType.Int, 4) }, 0);
        var second = new WsBlockReader(BuildIntBlock(2, 3, 4, 0x00), new[] { TdColumn.Create("v", TdDataType.Int, 4) }, 0);

        var rows = new Object?[4][];
        Assert.Equal(2, first.ReadAll(rows, 0));
        Assert.Equal(2, second.ReadAll(rows, 2));

        Assert.Equal(1, rows[0][0]);
        Assert.Equal(2, rows[1][0]);
        Assert.Equal(3, rows[2][0]);
        Assert.Equal(4, rows[3][0]);
    }

    [Fact]
    [System.ComponentModel.DisplayName("按列类型无装箱读取定长与字符串列")]
    public void TryReadTypedValues()
    {
        var block = BuildTypedBlock();
        var columns = new[]
        {
            TdColumn.Create("ts", TdDataType.Timestamp, 8),
            TdColumn.Create("i", TdDataType.Int, 4),
            TdColumn.Create("b", TdDataType.BigInt, 8),
            TdColumn.Create("n", TdDataType.NChar, 16),
        };
        var reader = new WsBlockReader(block, columns, 0, TimeZoneInfo.Utc);

        Assert.True(reader.TryReadDateTime(0, 0, out var ts0));
        Assert.Equal(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(1700000000000), ts0);

        Assert.True(reader.TryReadInt32(0, 1, out var i0));
        Assert.Equal(10, i0);
        Assert.False(reader.TryReadInt32(1, 1, out _));

        Assert.True(reader.TryReadInt64(0, 2, out var b0));
        Assert.Equal(100L, b0);

        // BigInt 收窄到 Int32 可能溢出，不安全，回退给调用方转换；Int 放宽到 Int64 安全
        Assert.False(reader.TryReadInt32(0, 2, out _));
        Assert.True(reader.TryReadInt64(0, 1, out var i0AsInt64));
        Assert.Equal(10L, i0AsInt64);

        Assert.True(reader.TryReadString(0, 3, out var n0));
        Assert.Equal("ab", n0);
        Assert.False(reader.TryReadString(1, 3, out _));

        // 列类型不匹配时回退给调用方转换
        Assert.False(reader.TryReadInt32(0, 3, out _));
        Assert.False(reader.TryReadDouble(0, 1, out _));
        Assert.False(reader.TryReadBoolean(0, 1, out _));
    }

    [Fact]
    [System.ComponentModel.DisplayName("按需解码行数据源跨越多个块")]
    public void RowSourceAcrossBlocks()
    {
        var columns = new[] { TdColumn.Create("v", TdDataType.Int, 4) };
        var blocks = new List<(Byte[] Data, Int32 Offset)>
        {
            (BuildIntBlock(2, 1, 2, 0x00), 0),
            (BuildIntBlock(2, 3, 4, 0x00), 0),
        };
        var source = new WsRowSource(blocks, columns, 0, TimeZoneInfo.Utc);

        Assert.Equal(4, source.RowCount);
        Assert.Equal(1, source.GetValue(0, 0));
        Assert.Equal(3, source.GetValue(2, 0));
        Assert.Equal(4, source.GetValue(3, 0));

        var rows = source.Materialize();
        Assert.Equal(4, rows.Length);
        Assert.Equal(2, rows[1][0]);
        Assert.Equal(4, rows[3][0]);
    }

    [Fact]
    [System.ComponentModel.DisplayName("结果集只按行取值时不物化整份行数组")]
    public void LazyResultRows()
    {
        var columns = new[] { TdColumn.Create("v", TdDataType.Int, 4) };
        var blocks = new List<(Byte[] Data, Int32 Offset)> { (BuildIntBlock(2, 10, 20, 0x00), 0) };
        var result = TdResult.FromSource(columns, new WsRowSource(blocks, columns, 0, TimeZoneInfo.Utc));

        // 行数直读数据源，不触发行数组
        Assert.Equal(2, result.RowCount);
        Assert.Equal("Columns=1, Rows=2", result.ToString());

        var rows = result.Rows;
        Assert.Equal(2, rows.Length);
        Assert.Equal(10, rows[0][0]);
        Assert.Same(rows, result.Rows);
        Assert.Same(rows, result.Rows);
    }

    /// <summary>按 UTF-32LE 生成定长字符串，尾部补零到指定字符数</summary>
    private static Byte[] BuildUtf32(String text, Int32 chars)
    {
        var padded = text.PadRight(chars, '\0');
        var bytes = new Byte[padded.Length * 4];
        System.Text.Encoding.UTF32.GetBytes(padded, 0, padded.Length, bytes, 0);

        return bytes;
    }

    private static Byte[] BuildTypedBlock()
    {
        const Int32 rows = 2;
        const Int32 cols = 4;
        const Int32 lengthOffset = 28 + cols * 5;
        const Int32 dataOffset = lengthOffset + cols * 4;

        // 定长列长度为 rows*size，变长列为偏移数组 + 数据区
        const Int32 tsSize = rows * 8;
        const Int32 intSize = rows * 4;
        const Int32 bigSize = rows * 8;
        var text = System.Text.Encoding.UTF32.GetBytes("ab");
        const Int32 varSize = 2 + 8;

        var block = new Byte[dataOffset + (1 + tsSize) + (1 + intSize) + (1 + bigSize) + (rows * 4 + varSize)];
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, rows);
        TdBinary.WriteInt32LE(block, 12, cols);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);

        block[28] = (Byte)TdDataType.Timestamp;
        block[33] = (Byte)TdDataType.Int;
        block[38] = (Byte)TdDataType.BigInt;
        block[43] = (Byte)TdDataType.NChar;

        TdBinary.WriteInt32LE(block, lengthOffset, tsSize);
        TdBinary.WriteInt32LE(block, lengthOffset + 4, intSize);
        TdBinary.WriteInt32LE(block, lengthOffset + 8, bigSize);
        TdBinary.WriteInt32LE(block, lengthOffset + 12, varSize);

        var offset = dataOffset;
        block[offset] = 0x00;
        TdBinary.WriteUInt64LE(block, offset + 1, 1700000000000);
        TdBinary.WriteUInt64LE(block, offset + 9, 1700000001000);
        offset += 1 + tsSize;

        block[offset] = 0x40;
        TdBinary.WriteInt32LE(block, offset + 1, 10);
        TdBinary.WriteInt32LE(block, offset + 5, 20);
        offset += 1 + intSize;

        block[offset] = 0x00;
        TdBinary.WriteUInt64LE(block, offset + 1, 100);
        TdBinary.WriteUInt64LE(block, offset + 9, 200);
        offset += 1 + bigSize;

        TdBinary.WriteInt32LE(block, offset, 0);
        TdBinary.WriteInt32LE(block, offset + 4, -1);
        TdBinary.WriteUInt16LE(block, offset + rows * 4, 8);
        Buffer.BlockCopy(text, 0, block, offset + rows * 4 + 2, text.Length);
        return block;
    }

    private static Byte[] BuildTwoFixedColumns()
    {
        const Int32 rows = 2;
        const Int32 cols = 2;
        const Int32 lengthOffset = 28 + cols * 5;
        const Int32 dataOffset = lengthOffset + cols * 4;
        var block = new Byte[dataOffset + 9 + 17];

        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, rows);
        TdBinary.WriteInt32LE(block, 12, cols);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);

        block[28] = (Byte)TdDataType.Int;
        block[33] = (Byte)TdDataType.BigInt;
        TdBinary.WriteInt32LE(block, lengthOffset, rows * 4);
        TdBinary.WriteInt32LE(block, lengthOffset + 4, rows * 8);

        var offset = dataOffset;
        block[offset] = 0;
        TdBinary.WriteInt32LE(block, offset + 1, 10);
        TdBinary.WriteInt32LE(block, offset + 5, 20);
        offset += 9;
        block[offset] = 0;
        TdBinary.WriteUInt64LE(block, offset + 1, 100);
        TdBinary.WriteUInt64LE(block, offset + 9, 200);
        return block;
    }

    private static Byte[] BuildTwoVariableColumns()
    {
        const Int32 rows = 2;
        const Int32 cols = 2;
        const Int32 lengthOffset = 28 + cols * 5;
        const Int32 dataOffset = lengthOffset + cols * 4;
        var block = new Byte[dataOffset + 17 + 32];

        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, rows);
        TdBinary.WriteInt32LE(block, 12, cols);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);

        block[28] = (Byte)TdDataType.Binary;
        block[33] = (Byte)TdDataType.NChar;
        TdBinary.WriteInt32LE(block, lengthOffset, 9);
        TdBinary.WriteInt32LE(block, lengthOffset + 4, 24);

        var offset = dataOffset;
        TdBinary.WriteInt32LE(block, offset, 0);
        TdBinary.WriteInt32LE(block, offset + 4, 5);
        TdBinary.WriteUInt16LE(block, offset + 8, 3);
        block[offset + 10] = (Byte)'a';
        block[offset + 11] = (Byte)'b';
        block[offset + 12] = (Byte)'c';
        TdBinary.WriteUInt16LE(block, offset + 13, 2);
        block[offset + 15] = (Byte)'d';
        block[offset + 16] = (Byte)'e';

        var column = dataOffset + 17;
        TdBinary.WriteInt32LE(block, column, 0);
        TdBinary.WriteInt32LE(block, column + 4, 18);
        TdBinary.WriteUInt16LE(block, column + 8, 16);
        for (var i = 0; i < 4; i++) block[column + 10 + i * 4] = (Byte)"abcd"[i];
        TdBinary.WriteUInt16LE(block, column + 26, 4);
        block[column + 28] = (Byte)'x';
        return block;
    }

    [Fact]
    public void ReadTimestampPrecision()
    {
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var milliseconds = 1700000000000L;

        var ms = new WsBlockReader(BuildTimestampBlock(milliseconds), new[] { TdColumn.Create("ts", TdDataType.Timestamp, 8) }, 0, TimeZoneInfo.Utc);
        Assert.Equal(epoch.AddMilliseconds(milliseconds).Ticks, ((DateTime)ms.ReadAll()[0][0]!).Ticks);

        var us = new WsBlockReader(BuildTimestampBlock(milliseconds * 1000), new[] { TdColumn.Create("ts", TdDataType.Timestamp, 8) }, 1, TimeZoneInfo.Utc);
        Assert.Equal(epoch.AddMilliseconds(milliseconds).Ticks, ((DateTime)us.ReadAll()[0][0]!).Ticks);

        var ns = new WsBlockReader(BuildTimestampBlock(milliseconds * 1000000), new[] { TdColumn.Create("ts", TdDataType.Timestamp, 8) }, 2, TimeZoneInfo.Utc);
        Assert.Equal(epoch.AddMilliseconds(milliseconds).Ticks, ((DateTime)ns.ReadAll()[0][0]!).Ticks);
    }

    [Fact]
    public void ReadDecimalColumns()
    {
        var d64 = new WsBlockReader(BuildDecimal64Block(1234), new[] { new TdColumn { Name = "d", DataType = TdDataType.Decimal64, Length = 8, Scale = 2 } }, 0);
        Assert.Equal(12.34m, d64.ReadAll()[0][0]);

        var d128 = new WsBlockReader(BuildDecimal128Block(1234), new[] { new TdColumn { Name = "d", DataType = TdDataType.Decimal, Length = 16, Scale = 2 } }, 0);
        Assert.Equal(12.34m, d128.ReadAll()[0][0]);
    }

    [Fact]
    public void ReadBlobColumn()
    {
        var block = BuildBlobBlock(new Byte[] { 1, 2, 3 });
        var reader = new WsBlockReader(block, new[] { TdColumn.Create("b", TdDataType.Blob, 16) }, 0);

        Assert.Equal(new Byte[] { 1, 2, 3 }, Assert.IsType<Byte[]>(reader.ReadAll()[0][0]));
    }

    private static Byte[] BuildTimestampBlock(Int64 value)
    {
        var block = new Byte[38 + 8];
        WriteSingleColumnHeader(block, 1, TdDataType.Timestamp, 8);
        block[37] = 0;
        TdBinary.WriteUInt64LE(block, 38, unchecked((UInt64)value));
        return block;
    }

    private static Byte[] BuildDecimal64Block(Int64 value)
    {
        var block = new Byte[38 + 8];
        WriteSingleColumnHeader(block, 1, TdDataType.Decimal64, 8);
        block[37] = 0;
        TdBinary.WriteUInt64LE(block, 38, unchecked((UInt64)value));
        return block;
    }

    private static Byte[] BuildDecimal128Block(Int64 value)
    {
        var block = new Byte[38 + 16];
        WriteSingleColumnHeader(block, 1, TdDataType.Decimal, 16);
        block[37] = 0;
        TdBinary.WriteUInt64LE(block, 38, unchecked((UInt64)value));
        TdBinary.WriteUInt64LE(block, 46, 0);
        return block;
    }

    private static Byte[] BuildBlobBlock(Byte[] value)
    {
        var block = new Byte[37 + 4 + 4 + value.Length];
        WriteSingleColumnHeader(block, 1, TdDataType.Blob, 4 + value.Length);
        TdBinary.WriteInt32LE(block, 37, 0);
        TdBinary.WriteUInt32LE(block, 41, (UInt32)value.Length);
        Buffer.BlockCopy(value, 0, block, 45, value.Length);
        return block;
    }

    private static void WriteSingleColumnHeader(Byte[] block, Int32 rows, TdDataType type, Int32 length)
    {
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, rows);
        TdBinary.WriteInt32LE(block, 12, 1);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);
        block[28] = (Byte)type;
        TdBinary.WriteInt32LE(block, 33, length);
    }

    private static Byte[] BuildIntBlock(Int32 rows, Int32 value1, Int32 value2, Byte bitmap)
    {
        var length = 37 + 1 + rows * 4;
        var block = new Byte[length];
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, length);
        TdBinary.WriteInt32LE(block, 8, rows);
        TdBinary.WriteInt32LE(block, 12, 1);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);
        block[28] = (Byte)TdDataType.Int;
        TdBinary.WriteInt32LE(block, 33, rows * 4);
        block[37] = bitmap;
        TdBinary.WriteInt32LE(block, 38, value1);
        TdBinary.WriteInt32LE(block, 42, value2);
        return block;
    }

    private static Byte[] BuildStringBlock(String value1, String value2)
    {
        var bytes1 = System.Text.Encoding.UTF8.GetBytes(value1);
        var bytes2 = System.Text.Encoding.UTF8.GetBytes(value2);
        var dataLength = 2 + bytes1.Length + 2 + bytes2.Length;
        var length = 37 + 8 + dataLength;
        var block = new Byte[length];
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, length);
        TdBinary.WriteInt32LE(block, 8, 2);
        TdBinary.WriteInt32LE(block, 12, 1);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);
        block[28] = (Byte)TdDataType.Binary;
        TdBinary.WriteInt32LE(block, 33, dataLength);
        TdBinary.WriteInt32LE(block, 37, 0);
        TdBinary.WriteInt32LE(block, 41, 2 + bytes1.Length);
        TdBinary.WriteUInt16LE(block, 45, (UInt16)bytes1.Length);
        Buffer.BlockCopy(bytes1, 0, block, 47, bytes1.Length);
        var offset2 = 47 + bytes1.Length;
        TdBinary.WriteUInt16LE(block, offset2, (UInt16)bytes2.Length);
        Buffer.BlockCopy(bytes2, 0, block, offset2 + 2, bytes2.Length);
        return block;
    }
}