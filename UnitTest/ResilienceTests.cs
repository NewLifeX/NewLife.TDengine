using System.Net;
using System.Net.WebSockets;
using System.Text;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>连接韧性测试：多地址故障转移、自动重连、读写超时、传输压缩</summary>
public class ResilienceTests
{
    [Fact]
    [System.ComponentModel.DisplayName("连接串解析多地址与新增选项")]
    public void ParseMultipleServers()
    {
        var builder = new TDengineConnectionStringBuilder("Server=ws://127.0.0.1:6041, ws://127.0.0.1:6042|ws://127.0.0.1:6043;AutoReconnect=false;ReconnectRetries=3;ReconnectInterval=2;ReadTimeout=5;WriteTimeout=6;UseCompression=true;Failover=true");

        Assert.Equal(3, builder.Servers.Length);
        Assert.Equal("ws://127.0.0.1:6042", builder.Servers[1]);

        var endpoints = builder.EndPoints;
        Assert.Equal(3, endpoints.Length);
        Assert.Equal(6041, endpoints[0].Port);
        Assert.Equal(6043, endpoints[2].Port);
        Assert.Equal(TdConnectionMode.WebSocket, endpoints[1].Mode);

        Assert.False(builder.AutoReconnect);
        Assert.Equal(3, builder.ReconnectRetries);
        Assert.Equal(2, builder.ReconnectInterval);
        Assert.Equal(5, builder.ReadTimeout);
        Assert.Equal(6, builder.WriteTimeout);
        Assert.True(builder.UseCompression);
        Assert.True(builder.Failover);
    }

    [Fact]
    [System.ComponentModel.DisplayName("默认选项保持旧行为")]
    public void DefaultOptions()
    {
        var builder = new TDengineConnectionStringBuilder("Server=http://127.0.0.1:6041");

        Assert.Single(builder.Servers);
        Assert.Single(builder.EndPoints);
        Assert.True(builder.AutoReconnect);
        Assert.Equal(1, builder.ReconnectRetries);
        Assert.Equal(0, builder.ReconnectInterval);
        Assert.Equal(0, builder.ReadTimeout);
        Assert.Equal(0, builder.WriteTimeout);
        Assert.False(builder.UseCompression);
        Assert.True(builder.Failover);
    }

    [Fact]
    [System.ComponentModel.DisplayName("首个地址不可用时自动切换到下一个")]
    public async Task Failover_UsesNextEndpoint()
    {
        using var server = new FakeRestServer2();
        server.Start();

        // 第一个地址指向必然无人监听的端口（不能用 server.Port+1，可能与 6041 等常用端口撞车）
        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"http://127.0.0.1:1,http://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();
        // 假 REST 服务对版本查询固定返回 1，能连上即说明已切到第二个地址
        Assert.Equal("1", connection.ServerVersion);

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT 1";
        Assert.Equal(1L, Convert.ToInt64(command.ExecuteScalar()));
    }

    [Fact]
    [System.ComponentModel.DisplayName("连接被对端关闭后自动重连并重试")]
    public async Task Reconnect_AfterPeerClose()
    {
        using var server = new FakeWsServer2 { AbortAfterFirstQuery = true };
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
            ReconnectRetries = 2,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT v FROM t";
        Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));

        // 第二次执行时旧连接已被对端关闭，驱动应自动重连后成功
        Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
        Assert.True(server.ConnectionCount >= 2);
    }

    [Fact]
    [System.ComponentModel.DisplayName("连接池复用已建立的 WebSocket 会话")]
    public async Task Pool_ReusesSession()
    {
        using var server = new FakeWsServer2();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        // 三条命令各开关一次连接，只应握手一次
        for (var i = 0; i < 3; i++)
        {
            using var connection = new TDengineConnection(builder.ConnectionString);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT v FROM t";
            Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
        }

        Assert.Equal(1, server.ConnectionCount);
    }

    [Fact]
    [System.ComponentModel.DisplayName("关闭连接池后每次打开都重新握手")]
    public async Task Pool_DisabledOpensEveryTime()
    {
        using var server = new FakeWsServer2();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
            Pooling = false,
        };

        for (var i = 0; i < 3; i++)
        {
            using var connection = new TDengineConnection(builder.ConnectionString);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT v FROM t";
            Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
        }

        Assert.Equal(3, server.ConnectionCount);
    }

    [Fact]
    [System.ComponentModel.DisplayName("切库后的会话不再放回连接池")]
    public async Task Pool_DropsSessionAfterChangeDatabase()
    {
        using var server = new FakeWsServer2();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        using (var connection = new TDengineConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();
            connection.ChangeDatabase("other_db");

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT v FROM t";
            Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
        }

        // 会话里已经带了别的库状态，下次打开必须重新握手
        using (var connection = new TDengineConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT v FROM t";
            Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
        }

        Assert.Equal(2, server.ConnectionCount);
    }

    [Fact]
    [System.ComponentModel.DisplayName("清空连接池后重新握手")]
    public async Task Pool_ClearForcesNewSession()
    {
        using var server = new FakeWsServer2();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        for (var i = 0; i < 2; i++)
        {
            using (var connection = new TDengineConnection(builder.ConnectionString))
            {
                await connection.OpenAsync();
            }

            // 会话此时已归还，清空后下一次打开必须重新握手
            TDengineConnection.ClearPool();
        }

        Assert.Equal(2, server.ConnectionCount);
    }

    [Fact]
    [System.ComponentModel.DisplayName("空闲超时的会话不再复用")]
    public async Task Pool_ExpiresIdleSession()
    {
        using var server = new FakeWsServer2();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
            PoolIdleTimeout = 1,
        };

        using (var connection = new TDengineConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();
        }

        // 超过 1 秒空闲后，池里的会话应被丢弃并重新握手
        await Task.Delay(1200);

        using (var connection = new TDengineConnection(builder.ConnectionString))
        {
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = "SELECT v FROM t";
            Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
        }

        Assert.Equal(2, server.ConnectionCount);
    }

    [Fact]
    [System.ComponentModel.DisplayName("读超时到点抛出连接级异常")]
    public async Task ReadTimeout_Throws()
    {
        using var server = new FakeWsServer2 { SilentAfterConnect = true };
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 30,
            ReadTimeout = 1,
            AutoReconnect = false,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT v FROM t";

        var watch = System.Diagnostics.Stopwatch.StartNew();
        var error = await Assert.ThrowsAsync<TDengineException>(() => Task.Run(() => command.ExecuteScalar()));
        watch.Stop();

        Assert.Contains("超时", error.Message);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"耗时 {watch.Elapsed}");
    }

    [Fact]
    [System.ComponentModel.DisplayName("开启传输压缩后仍能正常查询")]
    public async Task Compression_QueryWorks()
    {
        using var server = new FakeWsServer2();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
            UseCompression = true,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT v FROM t";
        Assert.Equal(7, Convert.ToInt32(command.ExecuteScalar()));
    }

    /// <summary>最小 REST 假服务，固定返回 1 行 1 列</summary>
    private sealed class FakeRestServer2 : IDisposable
    {
        private readonly HttpListener _listener = new();
        private Task? _loop;

        public Int32 Port { get; }

        public FakeRestServer2()
        {
            Port = GetFreePort();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        }

        public void Start()
        {
            _listener.Start();
            _loop = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await _listener.GetContextAsync(); }
                    catch { break; }

                    try
                    {
                        var body = "{\"code\":0,\"column_meta\":[[\"1\",\"BIGINT\",8]],\"data\":[[1]],\"rows\":1}";
                        if (context.Request.Url!.AbsolutePath.Contains("server_version", StringComparison.OrdinalIgnoreCase)) { }
                        var bytes = Encoding.UTF8.GetBytes(body);
                        context.Response.ContentType = "application/json";
                        context.Response.ContentLength64 = bytes.Length;
                        await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                        context.Response.Close();
                    }
                    catch
                    {
                        // 客户端提前断开
                    }
                }
            });
        }

        public void Dispose()
        {
            try { _listener.Stop(); } catch { }
            try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _listener.Close();
        }
    }

    /// <summary>最小 /ws 假服务：conn + 二进制查询 + 取块</summary>
    private sealed class FakeWsServer2 : IDisposable
    {
        private readonly HttpListener _listener = new();
        private Task? _loop;
        private Int32 _connections;

        public Int32 Port { get; }
        public Int32 ConnectionCount => _connections;

        /// <summary>回答完第一次查询后断开连接</summary>
        public Boolean AbortAfterFirstQuery { get; set; }

        /// <summary>conn 之后不再应答，用于触发读超时</summary>
        public Boolean SilentAfterConnect { get; set; }

        public FakeWsServer2()
        {
            Port = GetFreePort();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        }

        public void Start()
        {
            _listener.Start();
            _loop = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await _listener.GetContextAsync(); }
                    catch { break; }

                    try
                    {
                        var wsContext = await context.AcceptWebSocketAsync(null);
                        _ = Task.Run(() => ServeAsync(wsContext.WebSocket));
                    }
                    catch
                    {
                        // 忽略握手失败
                    }
                }
            });
        }

        private async Task ServeAsync(WebSocket socket)
        {
            Interlocked.Increment(ref _connections);
            var buffer = new Byte[64 * 1024];
            var served = false;
            try
            {
                while (socket.State == WebSocketState.Open)
                {
                    var length = 0;
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<Byte>(buffer, length, buffer.Length - length), default);
                        if (result.MessageType == WebSocketMessageType.Close) return;
                        length += result.Count;
                    } while (!result.EndOfMessage);

                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        var text = Encoding.UTF8.GetString(buffer, 0, length);
                        if (text.Contains("conn", StringComparison.Ordinal))
                        {
                            var reqId = ParseReqId(text);
                            await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{reqId},\"version\":\"3.3.6.13\"}}");
                            if (SilentAfterConnect) return;
                            continue;
                        }

                        return;
                    }

                    // 二进制：action 6 查询、action 7 取块
                    var action = BitConverter.ToUInt64(buffer, 16);
                    if (action == 6)
                    {
                        var reqId = BitConverter.ToUInt64(buffer, 0);
                        await SendTextAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"binary_query\",\"req_id\":{reqId},\"id\":1,\"is_update\":false,\"affected_rows\":0,\"fields_count\":1,\"fields_names\":[\"v\"],\"fields_types\":[4],\"fields_lengths\":[4],\"precision\":0}}");
                    }
                    else if (action == 7)
                    {
                        await SendBinaryAsync(socket, BuildIntFetchResponse(7));
                        if (AbortAfterFirstQuery && !served)
                        {
                            served = true;
                            socket.Abort();
                            return;
                        }
                    }
                }
            }
            catch
            {
                // 连接被客户端关闭
            }
        }

        private static Int64 ParseReqId(String json)
        {
            var index = json.IndexOf("\"req_id\":", StringComparison.Ordinal);
            if (index < 0) return 0;

            var start = index + 9;
            var end = start;
            while (end < json.Length && Char.IsDigit(json[end])) end++;
            return Int64.Parse(json.Substring(start, end - start));
        }

        private static Task SendTextAsync(WebSocket socket, String text) =>
            socket.SendAsync(new ArraySegment<Byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, default);

        private static Task SendBinaryAsync(WebSocket socket, Byte[] data) =>
            socket.SendAsync(new ArraySegment<Byte>(data), WebSocketMessageType.Binary, true, default);

        /// <summary>构造 /ws 取块响应：51 字节头部 + 1 行 INT 块，finished=true</summary>
        private static Byte[] BuildIntFetchResponse(Int32 value)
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

            var response = new Byte[55 + block.Length];
            TdBinary.WriteUInt64LE(response, 0, 0);
            TdBinary.WriteUInt64LE(response, 8, 7);
            TdBinary.WriteUInt16LE(response, 16, 1);
            TdBinary.WriteUInt64LE(response, 18, 1000);
            TdBinary.WriteUInt64LE(response, 26, 1);
            TdBinary.WriteInt32LE(response, 34, 0);
            TdBinary.WriteInt32LE(response, 38, 0);
            TdBinary.WriteUInt64LE(response, 42, 1);
            response[50] = 1;
            TdBinary.WriteInt32LE(response, 51, block.Length);
            Buffer.BlockCopy(block, 0, response, 55, block.Length);
            return response;
        }

        public void Dispose()
        {
            try { _listener.Stop(); } catch { }
            try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _listener.Close();
        }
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