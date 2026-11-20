using NewLife.TDengine;

namespace UnitTest;

/// <summary>数据类型与地址解析测试</summary>
public class TdDataTypeTests
{
    [Theory]
    [InlineData("TINYINT UNSIGNED", TdDataType.UTinyInt)]
    [InlineData("SMALLINT UNSIGNED", TdDataType.USmallInt)]
    [InlineData("INT UNSIGNED", TdDataType.UInt)]
    [InlineData("BIGINT UNSIGNED", TdDataType.UBigInt)]
    [InlineData("VARCHAR", TdDataType.Binary)]
    [InlineData("BLOB", TdDataType.Blob)]
    [InlineData("GEOMETRY", TdDataType.Geometry)]
    [InlineData("TIMESTAMP", TdDataType.Timestamp)]
    [InlineData("NCHAR", TdDataType.NChar)]
    [InlineData("VARBINARY", TdDataType.VarBinary)]
    [InlineData("NULL", TdDataType.Null)]
    [InlineData("UNKNOWN-TYPE", TdDataType.Unknown)]
    public void ParseTypeName(String typeName, TdDataType expected) => Assert.Equal(expected, TdDataTypeHelper.Parse(typeName));

    [Fact]
    public void ParseDecimal()
    {
        Assert.Equal(TdDataType.Decimal, TdDataTypeHelper.Parse("DECIMAL(8, 4)"));
        TdDataTypeHelper.ParseDecimal("DECIMAL(8, 4)", out var precision, out var scale);
        Assert.Equal(8, precision);
        Assert.Equal(4, scale);
    }

    [Fact]
    public void TypeMapping()
    {
        Assert.Equal(typeof(Boolean), TdDataType.Bool.ToType());
        Assert.Equal(typeof(Int64), TdDataType.BigInt.ToType());
        Assert.Equal(typeof(Byte[]), TdDataType.VarBinary.ToType());
        Assert.Equal(typeof(DateTime), TdDataType.Timestamp.ToType());
        Assert.Equal(typeof(Decimal), TdDataType.Decimal.ToType());
        Assert.Equal("TINYINT UNSIGNED", TdDataType.UTinyInt.ToTypeName());
        Assert.True(TdDataType.NChar.IsVariableLength());
        Assert.False(TdDataType.Int.IsVariableLength());
        Assert.Equal(TdDataType.Timestamp, TdDataTypeHelper.FromCode(9));
        Assert.Equal(TdDataType.Unknown, TdDataTypeHelper.FromCode(999));
    }

    [Fact]
    public void Column()
    {
        var column = TdColumn.Create("name", TdDataType.NChar, 32);
        Assert.Equal("name", column.Name);
        Assert.Equal("NCHAR", column.TypeName);
        Assert.Equal(typeof(String), column.ClrType);
        Assert.Contains("name", column.ToString());
    }

    [Theory]
    [InlineData("https://127.0.0.1", TdConnectionMode.Rest, 443)]
    [InlineData("wss://127.0.0.1", TdConnectionMode.WebSocket, 443)]
    [InlineData("tcp://[::1]:6030", TdConnectionMode.Rpc, 6030)]
    public void Endpoint(String server, TdConnectionMode mode, Int32 port)
    {
        var endpoint = TdEndpoint.Parse(server);
        Assert.Equal(mode, endpoint.Mode);
        Assert.Equal(port, endpoint.Port);
    }

    [Fact]
    public void ProtocolNative()
    {
        var builder = new TDengineConnectionStringBuilder("Server=127.0.0.1;Protocol=Native");
        Assert.Equal(TdConnectionMode.Rpc, builder.Mode);
        Assert.Equal(6030, builder.EndPoint.Port);
    }
}
