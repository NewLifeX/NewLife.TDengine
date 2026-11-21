using System.Text;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>Schemaless 写入：假服务端协议校验 + 真实服务端落库验证</summary>
public class SchemalessTests
{
    [Fact]
    [System.ComponentModel.DisplayName("Schemaless 请求报文包含协议、精度、TTL 与数据")]
    public async Task Request_HasExpectedPayload()
    {
        using var server = new FakeWs();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Database = "nl_sml",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await connection.WriteSchemalessAsync("weather,city=sh all temp=1.5 1700000000000", TdSchemalessProtocol.Line, TdSchemalessPrecision.NanoSecond, 30);

        var text = server.LastInsertText;
        Assert.NotNull(text);
        Assert.Contains("\"action\":\"insert\"", text);
        Assert.Contains("\"protocol\":1", text);
        Assert.Contains("\"precision\":\"ns\"", text);
        Assert.Contains("\"ttl\":30", text);
        Assert.Contains("weather,city=sh all temp=1.5", text);
    }

    [Fact]
    [System.ComponentModel.DisplayName("Schemaless 报文按 JSON 规则转义特殊字符")]
    public async Task Request_EscapesSpecialCharacters()
    {
        using var server = new FakeWs();
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Database = "nl_sml",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        // 引号、反斜杠、换行、制表、控制字符、中文与 emoji 都要能原样往返
        var payload = "weather,city=sh temp=1.5 1700000000000\nweather,city=\"bj\\\\x\" temp=2.5 1700000001000\n中文=测试\ttab:\u0001 emoji:😀";

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();
        await connection.WriteSchemalessAsync(payload);

        var text = server.LastInsertText;
        Assert.NotNull(text);

        using var document = System.Text.Json.JsonDocument.Parse(text!);
        var data = document.RootElement.GetProperty("args").GetProperty("data").GetString();
        Assert.Equal(payload, data);
    }

    [Fact]
    [System.ComponentModel.DisplayName("Schemaless 服务端错误码转为驱动异常")]
    public async Task Error_IsMapped()
    {
        using var server = new FakeWs { InsertError = "syntax error" };
        server.Start();

        var builder = new TDengineConnectionStringBuilder
        {
            Server = $"ws://127.0.0.1:{server.Port}",
            Database = "nl_sml",
            Username = "root",
            Password = "taosdata",
            Timeout = 5,
            CommandTimeout = 5,
        };

        using var connection = new TDengineConnection(builder.ConnectionString);
        await connection.OpenAsync();

        var error = await Assert.ThrowsAsync<TDengineException>(() => connection.WriteSchemalessAsync("bad line"));
        Assert.Contains("syntax error", error.Message);
    }

    [Fact]
    [System.ComponentModel.DisplayName("真实服务端：行协议写入后可按表查询")]
    public async Task RealServer_LineProtocol()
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
            };

            using var connection = new TDengineConnection(builder.ConnectionString);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE IF NOT EXISTS {database}";
            await command.ExecuteNonQueryAsync();

            connection.ChangeDatabase(database);

            var lines = String.Join("\n",
                "sensor,area=north temp=21.5,hum=40 1700000000000",
                "sensor,area=north temp=22.5,hum=41 1700000001000",
                "sensor,area=south temp=25.5,hum=50 1700000002000");
            await connection.WriteSchemalessAsync(lines, TdSchemalessProtocol.Line, TdSchemalessPrecision.MilliSecond);

            command.CommandText = "SELECT COUNT(*) FROM sensor";
            var count = Convert.ToInt64(await command.ExecuteScalarAsync());
            Assert.Equal(3L, count);
        }
        finally
        {
            await RealServerHelper.DropDatabase("http", database);
        }
    }

    /// <summary>最小 /ws 假服务：conn + insert</summary>
    private sealed class FakeWs : IDisposable
    {
        private readonly System.Net.HttpListener _listener = new();
        private Task? _loop;

        public Int32 Port { get; }
        public String? LastInsertText { get; private set; }
        public String? InsertError { get; set; }

        public FakeWs()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            Port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
        }

        public void Start()
        {
            _listener.Start();
            _loop = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    System.Net.HttpListenerContext context;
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

        private async Task ServeAsync(System.Net.WebSockets.WebSocket socket)
        {
            var buffer = new Byte[16 * 1024];
            try
            {
                while (socket.State == System.Net.WebSockets.WebSocketState.Open)
                {
                    var length = 0;
                    System.Net.WebSockets.WebSocketReceiveResult result;
                    do
                    {
                        result = await socket.ReceiveAsync(new ArraySegment<Byte>(buffer, length, buffer.Length - length), default);
                        if (result.MessageType == System.Net.WebSockets.WebSocketMessageType.Close) return;
                        length += result.Count;
                    } while (!result.EndOfMessage);

                    var text = Encoding.UTF8.GetString(buffer, 0, length);
                    var reqId = ParseReqId(text);
                    if (text.Contains("\"action\":\"conn\""))
                    {
                        await SendAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"conn\",\"req_id\":{reqId},\"version\":\"3.3.6.13\"}}");
                    }
                    else if (text.Contains("\"action\":\"insert\""))
                    {
                        LastInsertText = text;
                        if (InsertError != null)
                            await SendAsync(socket, $"{{\"code\":975,\"message\":\"{InsertError}\",\"action\":\"insert\",\"req_id\":{reqId}}}");
                        else
                            await SendAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"insert\",\"req_id\":{reqId},\"timing\":15}}");
                    }
                    else if (text.Contains("\"action\":\"query\""))
                    {
                        await SendAsync(socket, $"{{\"code\":0,\"message\":\"\",\"action\":\"query\",\"req_id\":{reqId},\"id\":0,\"is_update\":true,\"affected_rows\":0}}");
                    }
                }
            }
            catch
            {
                // 连接关闭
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

        private static Task SendAsync(System.Net.WebSockets.WebSocket socket, String text) =>
            socket.SendAsync(new ArraySegment<Byte>(Encoding.UTF8.GetBytes(text)), System.Net.WebSockets.WebSocketMessageType.Text, true, default);

        public void Dispose()
        {
            try { _listener.Stop(); } catch { }
            try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { }
            _listener.Close();
        }
    }
}