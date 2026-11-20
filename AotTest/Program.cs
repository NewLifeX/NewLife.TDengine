using System.Globalization;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

// NativeAOT 冒烟：验证驱动在裁剪 + AOT 编译后仍能连接、执行 DDL/DML 并读取各类结果
var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
if (server.IsNullOrWhiteSpace())
{
    Console.WriteLine("SKIP: TDENGINE_SERVER 未设置");
    return 0;
}

var uri = new Uri(server);
var database = "nl_aot_" + Guid.NewGuid().ToString("N")[..8];
var failed = 0;

foreach (var scheme in new[] { "http", "ws" })
{
    var builder = new UriBuilder(uri) { Scheme = scheme, Path = String.Empty, Query = String.Empty, Fragment = String.Empty };
    var url = builder.Uri.ToString().TrimEnd('/');
    Console.WriteLine($"== {scheme} {url}");

    try
    {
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

        var ts = reader.GetDateTime(0).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        var name = reader.GetString(1);
        var v = reader.GetDouble(2);
        var d = reader.GetDecimal(3);
        var flag = reader.GetBoolean(4);
        Console.WriteLine($"   row: {ts}, {name}, {v}, {d}, {flag}");

        if (ts != "2026-11-20 10:00:00.123" || name != "中文AOT" || Math.Abs(v - 3.5) > 1e-9 || d != 12.34m || !flag)
            throw new InvalidOperationException("读取值与写入值不一致");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"   FAIL: {ex}");
    }
}

try
{
    var builder = new UriBuilder(uri) { Scheme = "http", Path = String.Empty, Query = String.Empty, Fragment = String.Empty };
    using var connection = new TDengineConnection(new TDengineConnectionStringBuilder { Server = builder.Uri.ToString().TrimEnd('/'), Timeout = 10 }.ConnectionString);
    await connection.OpenAsync();
    using var command = connection.CreateCommand();
    command.CommandText = $"DROP DATABASE IF EXISTS {database}";
    await command.ExecuteNonQueryAsync();
}
catch (Exception ex)
{
    Console.WriteLine($"cleanup failed: {ex.Message}");
}

Console.WriteLine(failed == 0 ? "AOT SMOKE OK" : $"AOT SMOKE FAILED: {failed}");
return failed;

static async Task<Int32> ExecuteAsync(TDengineConnection connection, String sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    return await command.ExecuteNonQueryAsync();
}
