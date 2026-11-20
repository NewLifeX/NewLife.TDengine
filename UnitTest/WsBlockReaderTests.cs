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
        TdBinary.WriteInt32LE(block, lengthOffset, 9);
        TdBinary.WriteInt32LE(block, lengthOffset + 4, 17);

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
        var block = new Byte[dataOffset + 17 + 17];

        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, rows);
        TdBinary.WriteInt32LE(block, 12, cols);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);

        block[28] = (Byte)TdDataType.Binary;
        block[33] = (Byte)TdDataType.NChar;
        TdBinary.WriteInt32LE(block, lengthOffset, 17);
        TdBinary.WriteInt32LE(block, lengthOffset + 4, 17);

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

        offset += 17;
        TdBinary.WriteInt32LE(block, offset, 0);
        TdBinary.WriteInt32LE(block, offset + 4, 6);
        TdBinary.WriteUInt16LE(block, offset + 8, 4);
        block[offset + 10] = (Byte)'a';
        block[offset + 11] = (Byte)'b';
        block[offset + 12] = (Byte)'c';
        block[offset + 13] = (Byte)'d';
        TdBinary.WriteUInt16LE(block, offset + 14, 1);
        block[offset + 16] = (Byte)'x';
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
        WriteSingleColumnHeader(block, 1, TdDataType.Timestamp, 9);
        block[37] = 0;
        TdBinary.WriteUInt64LE(block, 38, unchecked((UInt64)value));
        return block;
    }

    private static Byte[] BuildDecimal64Block(Int64 value)
    {
        var block = new Byte[38 + 8];
        WriteSingleColumnHeader(block, 1, TdDataType.Decimal64, 9);
        block[37] = 0;
        TdBinary.WriteUInt64LE(block, 38, unchecked((UInt64)value));
        return block;
    }

    private static Byte[] BuildDecimal128Block(Int64 value)
    {
        var block = new Byte[38 + 16];
        WriteSingleColumnHeader(block, 1, TdDataType.Decimal, 17);
        block[37] = 0;
        TdBinary.WriteUInt64LE(block, 38, unchecked((UInt64)value));
        TdBinary.WriteUInt64LE(block, 46, 0);
        return block;
    }

    private static Byte[] BuildBlobBlock(Byte[] value)
    {
        var block = new Byte[37 + 4 + 4 + value.Length];
        WriteSingleColumnHeader(block, 1, TdDataType.Blob, 4 + 4 + value.Length);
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
        TdBinary.WriteInt32LE(block, 33, 1 + rows * 4);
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
        TdBinary.WriteInt32LE(block, 33, 8 + dataLength);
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