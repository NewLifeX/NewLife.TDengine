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
                Assert.Equal(WebSocketMessageType.Text, query.Type);
                var queryText = Encoding.UTF8.GetString(query.Data);
                Assert.Contains("\"action\":\"query\"", queryText);
                Assert.Contains("SELECT SERVER_VERSION()", queryText);
                var queryReqId = GetReqId(queryText);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"query\",\"req_id\":{queryReqId},\"id\":1,\"is_update\":false,\"affected_rows\":0,\"fields_count\":1,\"fields_names\":[\"server_version\"],\"fields_types\":[8],\"fields_lengths\":[32],\"precision\":0}}");

                var fetch1 = await ReceiveAsync(socket);
                var fetchText1 = Encoding.UTF8.GetString(fetch1.Data);
                Assert.Contains("\"action\":\"fetch\"", fetchText1);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"fetch\",\"req_id\":{GetReqId(fetchText1)},\"id\":1,\"completed\":false,\"rows\":1,\"lengths\":[12]}}");

                var fetchBlock = await ReceiveAsync(socket);
                var fetchBlockText = Encoding.UTF8.GetString(fetchBlock.Data);
                Assert.Contains("\"action\":\"fetch_block\"", fetchBlockText);
                await SendBinaryAsync(socket, BuildFetchBlockResponse(1, BuildStringBlock("3.0.0.0")));

                var fetch2 = await ReceiveAsync(socket);
                var fetchText2 = Encoding.UTF8.GetString(fetch2.Data);
                Assert.Contains("\"action\":\"fetch\"", fetchText2);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"fetch\",\"req_id\":{GetReqId(fetchText2)},\"id\":1,\"completed\":true}}");

                // 结果已取完，服务端会自动释放，驱动不再发 free_result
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
            var builder = new TDengineConnectionStringBuilder { Server = $"ws://127.0.0.1:{port}", WsProtocol = "rest" };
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

    [Fact]
    [System.ComponentModel.DisplayName("服务端没有 /ws 入口时自动回退 /rest/ws")]
    public async Task FallbackToRestWs()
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
                // 第一次请求打到 /ws：模拟老版本 taosAdapter，直接 404
                var first = await listener.GetContextAsync();
                Assert.Equal("/ws", first.Request.Url!.AbsolutePath);
                first.Response.StatusCode = 404;
                first.Response.Close();

                // 回退后打到 /rest/ws：按 JSON 协议应答
                var context = await listener.GetContextAsync();
                Assert.Equal("/rest/ws", context.Request.Url!.AbsolutePath);
                Assert.True(context.Request.IsWebSocketRequest);

                var wsContext = await context.AcceptWebSocketAsync(null);
                var socket = wsContext.WebSocket;

                var conn = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Text, conn.Type);
                var connReqId = GetReqId(Encoding.UTF8.GetString(conn.Data));
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{connReqId}}}");

                // 回退后 conn 不带版本，驱动会补一次 SELECT SERVER_VERSION()
                var query = await ReceiveAsync(socket);
                var queryText = Encoding.UTF8.GetString(query.Data);
                Assert.Contains("SELECT SERVER_VERSION()", queryText);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"query\",\"req_id\":{GetReqId(queryText)},\"id\":1,\"is_update\":false,\"affected_rows\":0,\"fields_count\":1,\"fields_names\":[\"server_version()\"],\"fields_types\":[8],\"fields_lengths\":[32],\"precision\":0}}");

                var fetch1 = await ReceiveAsync(socket);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"fetch\",\"req_id\":{GetReqId(Encoding.UTF8.GetString(fetch1.Data))},\"id\":1,\"completed\":false,\"rows\":1,\"lengths\":[12]}}");

                var fetchBlock = await ReceiveAsync(socket);
                Assert.Contains("fetch_block", Encoding.UTF8.GetString(fetchBlock.Data));
                await SendBinaryAsync(socket, BuildFetchBlockResponse(1, BuildStringBlock("3.0.0.0")));

                var fetch2 = await ReceiveAsync(socket);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"fetch\",\"req_id\":{GetReqId(Encoding.UTF8.GetString(fetch2.Data))},\"id\":1,\"completed\":true}}");

                // 结果已取完，不再有 free_result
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
            var builder = new TDengineConnectionStringBuilder { Server = $"ws://127.0.0.1:{port}", Timeout = 5 };
            using var session = new WsSession(builder);
            await session.OpenAsync(cts.Token);

            var result = await session.ExecuteAsync("SELECT SERVER_VERSION()", cts.Token);
            Assert.Single(result.Columns);
            Assert.Equal("3.0.0.0", Encoding.UTF8.GetString((Byte[])result.Rows[0][0]!));

            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(serverError);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    [System.ComponentModel.DisplayName("/ws 原生二进制协议：查询帧与取块帧握手")]
    public async Task QueryServerVersion_Native()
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
                Assert.Equal("/ws", context.Request.Url!.AbsolutePath);

                var wsContext = await context.AcceptWebSocketAsync(null);
                var socket = wsContext.WebSocket;

                // conn：文本帧
                var conn = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Text, conn.Type);
                var connReqId = GetReqId(Encoding.UTF8.GetString(conn.Data));
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{connReqId},\"version\":\"3.3.6.13\"}}");

                // 查询：二进制帧，30 字节头部 + SQL
                var query = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Binary, query.Type);
                Assert.Equal(6UL, BitConverter.ToUInt64(query.Data, 16));
                Assert.Equal((UInt16)1, BitConverter.ToUInt16(query.Data, 24));
                var sqlLength = BitConverter.ToInt32(query.Data, 26);
                Assert.Equal("SELECT SERVER_VERSION()", Encoding.UTF8.GetString(query.Data, 30, sqlLength));
                var queryReqId = BitConverter.ToUInt64(query.Data, 0);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"binary_query\",\"req_id\":{queryReqId},\"id\":1,\"is_update\":false,\"affected_rows\":0,\"fields_count\":1,\"fields_names\":[\"server_version\"],\"fields_types\":[8],\"fields_lengths\":[32],\"precision\":0}}");

                // 取块：二进制帧
                var fetch = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Binary, fetch.Type);
                Assert.Equal(7UL, BitConverter.ToUInt64(fetch.Data, 16));
                Assert.Equal(1UL, BitConverter.ToUInt64(fetch.Data, 8));
                await SendBinaryAsync(socket, BuildNativeFetchResponse(BuildStringBlock("3.0.0.0"), finished: false));

                // 再取一次：finished
                var fetch2 = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Binary, fetch2.Type);
                await SendBinaryAsync(socket, BuildNativeFetchResponse(null, finished: true));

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

            Assert.Equal("3.3.6.13", session.ServerVersion);

            var result = await session.ExecuteAsync("SELECT SERVER_VERSION()", cts.Token);
            Assert.Single(result.Columns);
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

    [Fact]
    [System.ComponentModel.DisplayName("/ws 原生二进制协议：块与完成标志同帧返回")]
    public async Task QueryServerVersion_NativeFinishedWithBlock()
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
                var wsContext = await context.AcceptWebSocketAsync(null);
                var socket = wsContext.WebSocket;

                var conn = await ReceiveAsync(socket);
                var connReqId = GetReqId(Encoding.UTF8.GetString(conn.Data));
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{connReqId},\"version\":\"3.3.6.13\"}}");

                var query = await ReceiveAsync(socket);
                var queryReqId = BitConverter.ToUInt64(query.Data, 0);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"binary_query\",\"req_id\":{queryReqId},\"id\":1,\"is_update\":false,\"affected_rows\":0,\"fields_count\":1,\"fields_names\":[\"server_version\"],\"fields_types\":[8],\"fields_lengths\":[32],\"precision\":0}}");

                // 一次取块就带完成标志，驱动必须收下块而不是丢弃
                var fetch = await ReceiveAsync(socket);
                Assert.Equal(WebSocketMessageType.Binary, fetch.Type);
                await SendBinaryAsync(socket, BuildNativeFetchResponse(BuildStringBlock("3.0.0.0"), finished: true));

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
            Assert.Equal(1, result.RowCount);
            Assert.Equal("3.0.0.0", Encoding.UTF8.GetString((Byte[])result.Rows[0][0]!));

            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(serverError);
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    [System.ComponentModel.DisplayName("结果未取完时仍需发送 free_result")]
    public async Task AbortQuery_SendsFreeResult()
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
                var wsContext = await context.AcceptWebSocketAsync(null);
                var socket = wsContext.WebSocket;

                var conn = await ReceiveAsync(socket);
                var connReqId = GetReqId(Encoding.UTF8.GetString(conn.Data));
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{connReqId},\"version\":\"3.3.6.13\"}}");

                var query = await ReceiveAsync(socket);
                var queryText = Encoding.UTF8.GetString(query.Data);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"query\",\"req_id\":{GetReqId(queryText)},\"id\":1,\"is_update\":false,\"affected_rows\":0,\"fields_count\":1,\"fields_names\":[\"v\"],\"fields_types\":[4],\"fields_lengths\":[4],\"precision\":0}}");

                // 先给一块数据，再给一个空块表示没有更多行（服务端未置 completed）
                var fetch1 = await ReceiveAsync(socket);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"fetch\",\"req_id\":{GetReqId(Encoding.UTF8.GetString(fetch1.Data))},\"id\":1,\"completed\":false,\"rows\":1,\"lengths\":[1]}}");
                var fetchBlock1 = await ReceiveAsync(socket);
                Assert.Contains("fetch_block", Encoding.UTF8.GetString(fetchBlock1.Data));
                await SendBinaryAsync(socket, BuildFetchBlockResponse(1, BuildIntBlock(7)));

                var fetch2 = await ReceiveAsync(socket);
                await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"fetch\",\"req_id\":{GetReqId(Encoding.UTF8.GetString(fetch2.Data))},\"id\":1,\"completed\":false,\"rows\":0}}");
                var fetchBlock2 = await ReceiveAsync(socket);
                Assert.Contains("fetch_block", Encoding.UTF8.GetString(fetchBlock2.Data));
                await SendBinaryAsync(socket, BuildFetchBlockResponse(1, BuildEmptyBlock()));

                // 未取完，驱动必须发 free_result
                var free = await ReceiveAsync(socket);
                Assert.Contains("free_result", Encoding.UTF8.GetString(free.Data));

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
            var builder = new TDengineConnectionStringBuilder { Server = $"ws://127.0.0.1:{port}", WsProtocol = "rest", Timeout = 5 };
            using var session = new WsSession(builder);
            await session.OpenAsync(cts.Token);

            var result = await session.ExecuteAsync("SELECT v FROM t", cts.Token);
            Assert.Equal(1, result.RowCount);
            Assert.Equal(7, result.Rows[0][0]);

            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(serverError);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static Int64 GetReqId(String json)
    {        var match = Regex.Match(json, "\"req_id\"\\s*:\\s*(\\d+)");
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
        TdBinary.WriteInt32LE(block, 33, dataLength);
        TdBinary.WriteInt32LE(block, 37, 0);
        TdBinary.WriteUInt16LE(block, 41, (UInt16)bytes.Length);
        Buffer.BlockCopy(bytes, 0, block, 43, bytes.Length);
        return block;
    }

    /// <summary>构造单列单行 INT 块</summary>
    private static Byte[] BuildIntBlock(Int32 value)
    {
        var block = new Byte[37 + 1 + 4];
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, 1);
        TdBinary.WriteInt32LE(block, 12, 1);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);
        block[28] = (Byte)TdDataType.Int;
        TdBinary.WriteInt32LE(block, 33, 4);
        block[37] = 0;
        TdBinary.WriteInt32LE(block, 38, value);
        return block;
    }

    /// <summary>构造单列零行块，用于模拟“没有更多数据”</summary>
    private static Byte[] BuildEmptyBlock()
    {
        var block = new Byte[37];
        TdBinary.WriteInt32LE(block, 0, 1);
        TdBinary.WriteInt32LE(block, 4, block.Length);
        TdBinary.WriteInt32LE(block, 8, 0);
        TdBinary.WriteInt32LE(block, 12, 1);
        TdBinary.WriteInt32LE(block, 16, 0);
        TdBinary.WriteUInt64LE(block, 20, 0);
        block[28] = (Byte)TdDataType.Int;
        TdBinary.WriteInt32LE(block, 33, 0);
        return block;
    }

    private static Byte[] BuildFetchBlockResponse(UInt64 resultId, Byte[] block)
    {
        // fetch_block 二进制响应：8 字节耗时 + 8 字节结果编号 + raw block
        var response = new Byte[16 + block.Length];
        TdBinary.WriteUInt64LE(response, 0, 1000);
        TdBinary.WriteUInt64LE(response, 8, resultId);
        Buffer.BlockCopy(block, 0, response, 16, block.Length);
        return response;
    }

    /// <summary>构造 /ws 取块响应：51 字节头部 + 可选 raw block</summary>
    private static Byte[] BuildNativeFetchResponse(Byte[]? block, Boolean finished)
    {
        var length = block == null ? 51 : 55 + block.Length;
        var response = new Byte[length];
        TdBinary.WriteUInt64LE(response, 0, 0);      // Flag
        TdBinary.WriteUInt64LE(response, 8, 7);      // Action
        TdBinary.WriteUInt16LE(response, 16, 1);     // Version
        TdBinary.WriteUInt64LE(response, 18, 1000);  // Time
        TdBinary.WriteUInt64LE(response, 26, 1);     // ReqID
        TdBinary.WriteInt32LE(response, 34, 0);      // Code
        TdBinary.WriteInt32LE(response, 38, 0);      // MessageLen
        TdBinary.WriteUInt64LE(response, 42, 1);     // ResultID
        response[50] = (Byte)(finished ? 1 : 0);     // Finished
        if (block == null) return response;

        TdBinary.WriteInt32LE(response, 51, block.Length);
        Buffer.BlockCopy(block, 0, response, 55, block.Length);
        return response;
    }
}
