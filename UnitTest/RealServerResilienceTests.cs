using System.Net;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>真实服务端上的连接韧性验证：故障转移、自动重连、传输压缩、读写超时</summary>
public class RealServerResilienceTests
{
    [Fact]
    [System.ComponentModel.DisplayName("真实服务端：首个地址不可用时故障转移到可用地址")]
    public async Task Failover_RealServer()
    {
        if (!RealServerHelper.Enabled) return;

        var server = RealServerHelper.MakeServer("ws");
        var dead = $"ws://127.0.0.1:{GetFreePort()}";

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"{dead},{server}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 30,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();

        Assert.Equal("3.3.6.13", connection.ServerVersion);

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SERVER_VERSION()";
        Assert.NotNull(command.ExecuteScalar());
    }

    [Fact]
    [System.ComponentModel.DisplayName("真实服务端：连接被对端断开后自动重连")]
    public async Task Reconnect_RealServer()
    {
        if (!RealServerHelper.Enabled) return;

        using var connection = RealServerHelper.NewConnection("ws", null);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync()));

        // 强制断开底层连接，模拟网络抖动/服务端重启
        var session = connection.Session;
        Assert.NotNull(session);
        session!.Dispose();

        var value = await command.ExecuteScalarAsync();
        Assert.Equal(1L, Convert.ToInt64(value));
    }

    [Fact]
    [System.ComponentModel.DisplayName("真实服务端：开启传输压缩后查询与写入正常")]
    public async Task Compression_RealServer()
    {
        if (!RealServerHelper.Enabled) return;

        var database = RealServerHelper.NewDatabase();
        try
        {
            var builder = new TDengineConnectionStringBuilder
            {
                Server = RealServerHelper.MakeServer("ws"),
                Username = "root",
                Password = "taosdata",
                Timeout = 10,
                CommandTimeout = 30,
                UseCompression = true,
            };

            using var connection = new TDengineConnection(builder.ConnectionString);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE IF NOT EXISTS {database}";
            await command.ExecuteNonQueryAsync();

            command.CommandText = "SELECT 1";
            Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync()));
        }
        finally
        {
            await RealServerHelper.DropDatabase("http", database);
        }
    }

    [Fact]
    [System.ComponentModel.DisplayName("真实服务端：设置读写超时不影响正常查询")]
    public async Task Timeouts_RealServer()
    {
        if (!RealServerHelper.Enabled) return;

        var builder = new TDengineConnectionStringBuilder
        {
            Server = RealServerHelper.MakeServer("ws"),
            Username = "root",
            Password = "taosdata",
            Timeout = 10,
            CommandTimeout = 30,
            ReadTimeout = 15,
            WriteTimeout = 15,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        Assert.Equal(1L, Convert.ToInt64(await command.ExecuteScalarAsync()));
    }

    private static Int32 GetFreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}