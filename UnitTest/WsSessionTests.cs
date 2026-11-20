using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.RegularExpressions;
using NewLife.TDengine;
using NewLife.TDengine.WebSocket;

namespace UnitTest;

/// <summary>WebSocket 端到端测试（本地假 taosAdapter）</summary>
public class WsSessionTests
{
    [Fact]
    public async Task QueryServerVersion()
    {
        var port = GetFreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        Exception? serverError = null;
        var server = Task.Run(async () =>
        {
            try
            {
                var context = await listener.GetContextAsync();
                Assert.True(context.Request.IsWebSocketRequest);

                var wsContext = await context.AcceptWebSocketAsync(null);
                var socket = wsContext.WebSocket;

                var conn = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Text, conn.Type);
                var connText = Encoding.UTF8.GetString(conn.Data);
                Assert.Contains("\"action\":\"conn\"", connText);
                var connReqId = GetReqId(connText);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{connReqId}}}");

                var query = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Binary, query.Type);
                var reqId = TdBinary.ReadUInt64LE(query.Data, 0);
                var sqlLength = TdBinary.ReadInt32LE(query.Data, 26);
                var sql = Encoding.UTF8.GetString(query.Data, 30, sqlLength);
                Assert.Equal("SELECT SERVER_VERSION()", sql);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"query\",\"req_id\":{reqId},\"id\":1,\"is_update\":false,\"fields_count\":1,\"fields_names\":[\"server_version\"],\"fields_types\":[8],\"fields_lengths\":[32],\"precision\":0,\"fields_precisions\":[0],\"fields_scales\":[0]}}");

                var fetch1 = await ReceiveAsync(socket);
                var fetchReqId1 = TdBinary.ReadUInt64LE(fetch1.Data, 0);
                await SendBinaryAsync(socket, BuildFetchResponse(fetchReqId1, false, BuildStringBlock("3.0.0.0")));

                var fetch2 = await ReceiveAsync(socket);
                var fetchReqId2 = TdBinary.ReadUInt64LE(fetch2.Data, 0);
                await SendBinaryAsync(socket, BuildFetchResponse(fetchReqId2, true, null));

                var free = await ReceiveAsync(socket);
                var freeText = Encoding.UTF8.GetString(free.Data);
                Assert.Contains("free_result", freeText);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"free_result\",\"req_id\":{GetReqId(freeText)}}}");

                socket.Abort();
            }
            catch (Exception ex)
            {
                serverError = ex;
            }
        });

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var builder = new TDengineConnectionStringBuilder { Server = $"ws://127.0.0.1:{port}" };
            using var session = new WsSession(builder);
            await session.OpenAsync(cts.Token);

            var result = await session.ExecuteAsync("SELECT SERVER_VERSION()", cts.Token);
            Assert.Single(result.Columns);
            Assert.Equal("server_version", result.Columns[0].Name);
            Assert.Single(result.Rows);
            Assert.Equal("3.0.0.0", Encoding.UTF8.GetString((Byte[])result.Rows[0][0]!));

            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(serverError);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static Int32 GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static Int64 GetReqId(String json)
    {
        var match = Regex.Match(json, "\"req_id\"\\s*:\\s*(\\d+)");
        Assert.True(match.Success);
        return Int64.Parse(match.Groups[1].Value);
    }

    private static async Task<(WebSocketMessageType Type, Byte[] Data)> ReceiveAsync(WebSocket socket)
    {
        var buffer = new Byte[8192];
        using var stream = new MemoryStream();
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<Byte>(buffer), CancellationToken.None);
            stream.Write(buffer, 0, result.Count);
        } while (!result.EndOfMessage);

        return (result.MessageType, stream.ToArray());
    }

    private static Task SendTextAsync(WebSocket socket, String text) => socket.SendAsync(new ArraySegment<Byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, CancellationToken.None);

    private static Task SendBinaryAsync(WebSocket socket, Byte[] data) => socket.SendAsync(new ArraySegment<Byte>(data), WebSocketMessageType.Binary, true, CancellationToken.None);

    private static Byte[] BuildStringBlock(String value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        var dataLength = 2 + bytes.Length;
        var length = 37 + 4 + dataLength;
        var block = new Byte[length];
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, length);
        TdBinary.WriteInt32LE(block, 8, 1);
        TdBinary.WriteInt32LE(block, 12, 1);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);
        block[28] = (Byte)TdDataType.Binary;
        TdBinary.WriteInt32LE(block, 33, 4 + dataLength);
        TdBinary.WriteInt32LE(block, 37, 0);
        TdBinary.WriteUInt16LE(block, 41, (UInt16)bytes.Length);
        Buffer.BlockCopy(bytes, 0, block, 43, bytes.Length);
        return block;
    }

    private static Byte[] BuildFetchResponse(UInt64 reqId, Boolean finished, Byte[]? block)
    {
        var blockLength = block?.Length ?? 0;
        var response = new Byte[55 + blockLength];
        TdBinary.WriteUInt64LE(response, 0, UInt64.MaxValue);
        TdBinary.WriteUInt64LE(response, 8, 7);
        TdBinary.WriteUInt16LE(response, 16, 1);
        TdBinary.WriteUInt64LE(response, 18, 0);
        TdBinary.WriteUInt64LE(response, 26, reqId);
        TdBinary.WriteUInt32LE(response, 34, 0);
        TdBinary.WriteUInt32LE(response, 38, 0);
        TdBinary.WriteUInt64LE(response, 42, 1);
        response[50] = finished ? (Byte)1 : (Byte)0;
        TdBinary.WriteUInt32LE(response, 51, (UInt32)blockLength);
        if (blockLength > 0) Buffer.BlockCopy(block!, 0, response, 55, blockLength);
        return response;
    }
}
