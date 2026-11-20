using System.Net;
using System.Net.Sockets;
using NewLife.TDengine;
using NewLife.TDengine.Protocol;

namespace UnitTest;

/// <summary>原生 RPC 2.x 端到端测试（本地假 taosd）</summary>
public class RpcSessionTests
{
    [Fact]
    public async Task ConnectAndVersion()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        Exception? serverError = null;
        var server = Task.Run(async () =>
        {
            try
            {
                using var client = await listener.AcceptTcpClientAsync();
                using var stream = client.GetStream();

                var header = await ReadExactAsync(stream, RpcHead.HeaderSize);
                var length = TdBinary.ReadInt32BE(header, 56);
                var rest = await ReadExactAsync(stream, length - RpcHead.HeaderSize);
                var frame = new Byte[length];
                Buffer.BlockCopy(header, 0, frame, 0, header.Length);
                Buffer.BlockCopy(rest, 0, frame, header.Length, rest.Length);

                var request = new RpcHead();
                Assert.True(request.Read(frame));
                Assert.Equal(MsgType.Connect, request.Type);
                Assert.Equal("root", request.Username);

                var response = new RpcHead
                {
                    Type = MsgType.ConnectResponse,
                    TranscationId = request.TranscationId,
                    LinkUid = request.LinkUid,
                    Ahandle = request.Ahandle,
                    SourceId = request.DestId,
                    DestId = request.SourceId,
                    MsgVersion = request.MsgVersion,
                    Payload = BuildConnectResponse("3.0.0.0"),
                    Timestamp = 1700000000,
                };
                var bytes = response.Write();
                await stream.WriteAsync(bytes, 0, bytes.Length);
                await stream.FlushAsync();
            }
            catch (Exception ex)
            {
                serverError = ex;
            }
        });

        try
        {
            var builder = new TDengineConnectionStringBuilder($"tcp://127.0.0.1:{port}");
            using var session = new RpcSession(builder);
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await session.OpenAsync(cts.Token);

            Assert.Equal("3.0.0.0", session.ServerVersion);

            var result = await session.ExecuteAsync("SELECT SERVER_VERSION()", cts.Token);
            Assert.Single(result.Columns);
            Assert.Equal("3.0.0.0", result.Rows[0][0]);

            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(serverError);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static Byte[] BuildConnectResponse(String serverVersion)
    {
        var payload = new Byte[723];
        TdBinary.WriteString(payload, 0, 11, "acct");
        TdBinary.WriteString(payload, 11, 12, serverVersion);
        TdBinary.WriteString(payload, 23, 40, "cluster");
        payload[63] = 1;
        payload[64] = 1;
        TdBinary.WriteInt32LE(payload, 67, 1234);

        var offset = 71;
        payload[offset++] = 0;
        payload[offset++] = 1;
        for (var i = 0; i < 5; i++)
        {
            TdBinary.WriteUInt16BE(payload, offset, (UInt16)(6030 + i));
            offset += 2;
        }
        for (var i = 0; i < 5; i++)
        {
            TdBinary.WriteString(payload, offset, 128, i == 0 ? "127.0.0.1" : String.Empty);
            offset += 128;
        }

        return payload;
    }

    private static async Task<Byte[]> ReadExactAsync(NetworkStream stream, Int32 count)
    {
        var buffer = new Byte[count];
        var offset = 0;
        while (offset < count)
        {
            var n = await stream.ReadAsync(buffer, offset, count - offset);
            if (n <= 0) throw new TDengineException("连接已关闭");

            offset += n;
        }
        return buffer;
    }
}
