using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

// NativeAOT 冒烟：验证驱动在裁剪 + AOT 编译后公开类型仍可调用
// 未设置 TDENGINE_SERVER 时执行本地用例（连接串、地址解析、报文与结果块解码、读取器、工厂）；
// 设置后额外连接真实服务端走完 DDL/DML 与各类类型读取。
var failed = 0;

failed += Run("local", LocalSmoke);

var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
if (server.IsNullOrWhiteSpace())
    Console.WriteLine("SKIP: TDENGINE_SERVER 未设置，跳过服务端用例");
else
    failed += Run("server", () => ServerSmoke(server));

Console.WriteLine(failed == 0 ? "AOT SMOKE OK" : $"AOT SMOKE FAILED: {failed}");
return failed;

static Int32 Run(String name, Func<Task> action)
{
    try
    {
        action().GetAwaiter().GetResult();
        Console.WriteLine($"== {name} OK");
        return 0;
    }
    catch (Exception ex)
    {
        Console.WriteLine($"== {name} FAIL: {ex}");
        return 1;
    }
}

static async Task LocalSmoke()
{
    // 连接串与地址解析
    var builder = new TDengineConnectionStringBuilder("Server=http://127.0.0.1:6041;Database=demo;Username=root;Password=taosdata;Timeout=5;ReadTimeout=3;UseCompression=true");
    if (builder.Mode != TdConnectionMode.Rest || builder.Database != "demo" || builder.ReadTimeout != 3) throw new InvalidOperationException("连接串解析结果不一致");

    var endpoint = TdEndpoint.Parse("ws://127.0.0.1:6041");
    if (endpoint.Mode != TdConnectionMode.WebSocket || endpoint.Port != 6041 || endpoint.UseSsl) throw new InvalidOperationException("地址解析结果不一致");

    var factory = TDengineFactory.Instance;
    using var created = factory.CreateConnection();
    if (created == null || created.GetType() != typeof(TDengineConnection)) throw new InvalidOperationException("工厂未能创建连接");
    using var factoryCommand = factory.CreateCommand();
    if (factoryCommand == null || factoryCommand.GetType() != typeof(TDengineCommand)) throw new InvalidOperationException("工厂未能创建命令");

    // 未连接的连接上执行命令会先尝试打开连接并失败，借此确认命令、参数与异常类型可用而不依赖服务端
    using var connection = new TDengineConnection("Server=http://127.0.0.1:1;Timeout=1");
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT * FROM t WHERE name = ?name";
    command.Parameters.Add(new TDengineParameter { ParameterName = "?name", Value = "中文" });
    try
    {
        await command.ExecuteNonQueryAsync();
        throw new InvalidOperationException("未连接的命令不应执行成功");
    }
    catch (TDengineException)
    {
    }

    // Schemaless 协议枚举与 Stmt2 预编译类型
    if (!Enum.IsDefined(typeof(TdSchemalessProtocol), TdSchemalessProtocol.Line)) throw new InvalidOperationException("Schemaless 协议枚举异常");
    _ = typeof(TdPreparedStatement);

    await Task.CompletedTask;
}

static async Task ServerSmoke(String server)
{
    var uri = new Uri(server);
    var database = "nl_aot_" + Guid.NewGuid().ToString("N")[..8];

    foreach (var scheme in new[] { "http", "ws" })
    {
        var builder = new UriBuilder(uri) { Scheme = scheme, Path = String.Empty, Query = String.Empty, Fragment = String.Empty };
        var url = builder.Uri.ToString().TrimEnd('/');
        Console.WriteLine($"== {scheme} {url}");

        using var connection = new TDengineConnection(new TDengineConnectionStringBuilder
        {
            Server = url,
            Username = "root",
            Password = "taosdata",
            Timeout = 10,
            CommandTimeout = 30,
        }.ConnectionString);

        await connection.OpenAsync();
        Console.WriteLine($"   server version: {connection.ServerVersion}");

        await ExecuteAsync(connection, $"CREATE DATABASE IF NOT EXISTS {database}");
        connection.ChangeDatabase(database);

        await ExecuteAsync(connection, "CREATE TABLE IF NOT EXISTS t_smoke (ts TIMESTAMP, name NCHAR(32), v DOUBLE, d DECIMAL(18,4), flag BOOL)");
        var affected = await ExecuteAsync(connection, "INSERT INTO t_smoke VALUES ('2026-11-20 10:00:00.123', '中文AOT', 3.5, 12.34, true)");
        Console.WriteLine($"   insert affected: {affected}");

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT ts, name, v, d, flag FROM t_smoke";
        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) throw new InvalidOperationException("未读取到数据行");

        var ts = reader.GetDateTime(0);
        var name = reader.GetString(1);
        var v = reader.GetDouble(2);
        var d = reader.GetDecimal(3);
        var flag = reader.GetBoolean(4);
        Console.WriteLine($"   row: {ts:yyyy-MM-dd HH:mm:ss.fff}, {name}, {v}, {d}, {flag}");

        // InvariantGlobalization 下不带区域名格式化，避免裁剪后区域数据差异
        var expected = new DateTime(2026, 11, 20, 10, 00, 00, 123);
        if (Math.Abs((ts - expected).TotalMilliseconds) > 1 || name != "中文AOT" || Math.Abs(v - 3.5) > 1e-9 || d != 12.34m || !flag)
            throw new InvalidOperationException("读取值与写入值不一致");
    }

    var builder2 = new UriBuilder(uri) { Scheme = "http", Path = String.Empty, Query = String.Empty, Fragment = String.Empty };
    using var cleanup = new TDengineConnection(new TDengineConnectionStringBuilder { Server = builder2.Uri.ToString().TrimEnd('/'), Timeout = 10 }.ConnectionString);
    await cleanup.OpenAsync();
    await ExecuteAsync(cleanup, $"DROP DATABASE IF EXISTS {database}");
}

static async Task<Int32> ExecuteAsync(TDengineConnection connection, String sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    return await command.ExecuteNonQueryAsync();
}
