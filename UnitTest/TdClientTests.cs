using NewLife;
using NewLife.TDengine;

namespace UnitTest;

/// <summary>真实服务端联调测试。设置 TDENGINE_SERVER 后执行</summary>
public class TdClientTests
{
    [Fact]
    public async Task ConnectAndQuery()
    {
        var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
        if (server.IsNullOrWhiteSpace()) return;

        var builder = new TDengineConnectionStringBuilder(server);
        using var client = new TdClient
        {
            Server = builder.Server,
            Database = builder.Database,
            Username = builder.Username,
            Password = builder.Password,
        };

        var result = await client.ConnectAsync();
        Assert.NotNull(result);
        Assert.True(result.RowCount > 0 || result.IsUpdate);
    }
}