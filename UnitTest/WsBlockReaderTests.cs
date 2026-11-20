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