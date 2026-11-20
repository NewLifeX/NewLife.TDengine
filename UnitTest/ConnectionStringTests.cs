using NewLife.TDengine;

namespace UnitTest;

/// <summary>连接字符串与 scheme 识别测试</summary>
public class ConnectionStringTests
{
    [Theory]
    [InlineData("http://127.0.0.1:6041", TdConnectionMode.Rest, 6041)]
    [InlineData("https://127.0.0.1", TdConnectionMode.Rest, 443)]
    [InlineData("ws://127.0.0.1", TdConnectionMode.WebSocket, 6041)]
    [InlineData("wss://127.0.0.1", TdConnectionMode.WebSocket, 443)]
    [InlineData("tcp://127.0.0.1", TdConnectionMode.Rpc, 6030)]
    [InlineData("udp://127.0.0.1", TdConnectionMode.Rpc, 6030)]
    [InlineData("127.0.0.1", TdConnectionMode.Rpc, 6030)]
    public void DetectScheme(String server, TdConnectionMode mode, Int32 port)
    {
        var builder = new TDengineConnectionStringBuilder { Server = server };
        Assert.Equal(mode, builder.Mode);
        Assert.Equal(port, builder.EndPoint.Port);
        Assert.Equal(mode, builder.EndPoint.Mode);
    }

    [Fact]
    public void ParseConnectionString()
    {
        var builder = new TDengineConnectionStringBuilder("Server=ws://127.0.0.1:6041;Database=test;Username=root;Password=taosdata;Timeout=12");
        Assert.Equal(TdConnectionMode.WebSocket, builder.Mode);
        Assert.Equal("test", builder.Database);
        Assert.Equal("root", builder.Username);
        Assert.Equal("taosdata", builder.Password);
        Assert.Equal(12, builder.Timeout);
    }

    [Fact]
    public void AliasKeys()
    {
        var builder = new TDengineConnectionStringBuilder("Data Source=http://127.0.0.1:6041;Initial Catalog=db1;User ID=u1;Pwd=p1");
        Assert.Equal("http://127.0.0.1:6041", builder.Server);
        Assert.Equal("db1", builder.Database);
        Assert.Equal("u1", builder.Username);
        Assert.Equal("p1", builder.Password);
    }

    [Fact]
    public void ProtocolOverride()
    {
        var builder = new TDengineConnectionStringBuilder("Server=127.0.0.1;Protocol=Rest");
        Assert.Equal(TdConnectionMode.Rest, builder.Mode);
        Assert.Equal(6041, builder.EndPoint.Port);
    }

    [Fact]
    public void MismatchThrows()
    {
        var builder = new TDengineConnectionStringBuilder("Server=tcp://127.0.0.1;Protocol=Rest");
        Assert.Throws<ArgumentException>(() => builder.EndPoint);
    }

    [Fact]
    public void UseSslUpgradesScheme()
    {
        var builder = new TDengineConnectionStringBuilder { Server = "http://127.0.0.1", UseSsl = true };
        Assert.Equal("https://127.0.0.1", builder.EndPoint.Uri.ToString().TrimEnd('/'));
    }

    [Fact]
    public void DefaultPortCanBeOverridden()
    {
        var builder = new TDengineConnectionStringBuilder { Server = "http://127.0.0.1", Port = 8888 };
        Assert.Equal(8888, builder.EndPoint.Port);
    }
}