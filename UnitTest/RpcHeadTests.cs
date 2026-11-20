using System.Reflection;
using NewLife;
using NewLife.Security;
using NewLife.TDengine.Protocol;

namespace UnitTest;

/// <summary>RPC 头部与样本包测试</summary>
public class RpcHeadTests
{
    private static Byte[]? GetFrame(String name)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(e => e.EndsWith(name, StringComparison.OrdinalIgnoreCase));
        if (resource == null) return null;

        using var stream = assembly.GetManifestResourceStream(resource);
        if (stream == null) return null;

        var buffer = new Byte[stream.Length];
        stream.ReadExactly(buffer, 0, buffer.Length);
        return buffer;
    }

    [Theory]
    [InlineData("connect_request.bin")]
    [InlineData("connect_response.bin")]
    [InlineData("createtable_request.bin")]
    [InlineData("createtable_response.bin")]
    [InlineData("query_req1.bin")]
    [InlineData("query_rsp1.bin")]
    [InlineData("query_req2.bin")]
    [InlineData("query_rsp2.bin")]
    [InlineData("query_req3.bin")]
    [InlineData("query_rsp3.bin")]
    [InlineData("query_req4.bin")]
    [InlineData("query_rsp4.bin")]
    [InlineData("supertable_req1.bin")]
    [InlineData("supertable_rsp1.bin")]
    public void ReadSamples(String name)
    {
        var frame = GetFrame(name);
        Assert.NotNull(frame);

        var head = new RpcHead();
        Assert.True(head.Read(frame!));
        Assert.Equal(1, head.Version);
        Assert.NotNull(head.Payload);
        Assert.True(head.Payload!.Length >= 0);
    }

    [Fact]
    public void WriteAndReadRoundTrip()
    {
        var payload = new Byte[] { 1, 2, 3, 4, 5 };
        var head = new RpcHead
        {
            Type = MsgType.Connect,
            TranscationId = 0x1234,
            LinkUid = 0x11223344,
            Ahandle = 2,
            SourceId = 1,
            Username = "root",
            MsgVersion = 0x00020200,
            Payload = payload,
            Secret = "taosdata".MD5(),
            Timestamp = 1700000000,
        };

        var frame = head.Write();
        var reply = new RpcHead();
        Assert.True(reply.Read(frame));
        Assert.Equal(MsgType.Connect, reply.Type);
        Assert.Equal((UInt16)0x1234, reply.TranscationId);
        Assert.Equal(0x11223344U, reply.LinkUid);
        Assert.Equal("root", reply.Username);
        Assert.Equal(payload, reply.Payload);
        Assert.NotNull(reply.Digest);
        Assert.Equal(16, reply.Digest!.Length);
    }

    [Fact]
    public void ParseConnectResponse()
    {
        var frame = GetFrame("connect_response.bin");
        Assert.NotNull(frame);

        var head = new RpcHead();
        Assert.True(head.Read(frame!));
        Assert.Equal(MsgType.ConnectResponse, head.Type);

        var response = new ConnectResponse();
        Assert.True(response.Read(head.Payload!));
        Assert.False(response.ServerVersion.IsNullOrEmpty());
        Assert.NotNull(response.EpSet);
        Assert.Equal(5, response.EpSet!.Ports.Length);
    }

    [Fact]
    public void ConnectMessageRoundTrip()
    {
        var message = new ConnectMsg
        {
            ClientVersion = "2.2.0.5",
            Db = "test",
            AppName = "UnitTest",
            ProcessId = 1234,
        };

        var buffer = message.Write();
        var reply = new ConnectMsg();
        Assert.True(reply.Read(buffer));
        Assert.Equal("2.2.0.5", reply.ClientVersion);
        Assert.Equal("test", reply.Db);
        Assert.Equal("UnitTest", reply.AppName);
        Assert.Equal(1234, reply.ProcessId);
    }
}