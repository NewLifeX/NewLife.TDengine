using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace Benchmark;

/// <summary>真实 TDengine 服务端基准：REST 与 WebSocket 的查询、写入路径</summary>
/// <remarks>需要设置环境变量 <c>TDENGINE_SERVER</c>，例如 <c>http://127.0.0.1:6041</c>。</remarks>
[MemoryDiagnoser]
[ShortRunJob]
public class ServerBenchmarks
{
    private TDengineConnection _rest = null!;
    private TDengineConnection _ws = null!;
    private TDengineConnection _wsRest = null!;
    private String _database = String.Empty;
    private Int64 _id;

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
        if (server.IsNullOrWhiteSpace()) throw new InvalidOperationException("请先设置 TDENGINE_SERVER，例如 http://127.0.0.1:6041");

        _database = "nl_bench_" + Guid.NewGuid().ToString("N")[..8];

        using (var connection = Create(server, "http", null))
        {
            connection.Open();
            Execute(connection, $"CREATE DATABASE IF NOT EXISTS {_database}");
        }

        using (var connection = Create(server, "http", _database))
        {
            connection.Open();
            Execute(connection, "CREATE TABLE IF NOT EXISTS t_small (ts TIMESTAMP, v INT)");
            Execute(connection, "CREATE TABLE IF NOT EXISTS t_write (ts TIMESTAMP, v INT)");

            for (var offset = 0; offset < 10000; offset += 2000)
            {
                var builder = new StringBuilder("INSERT INTO t_small VALUES ");
                for (var i = offset; i < offset + 2000; i++)
                {
                    var ts = new DateTime(2026, 1, 1).AddSeconds(i).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                    builder.Append($"('{ts}', {i}) ");
                }
                Execute(connection, builder.ToString());
            }
        }

        _rest = Create(server, "http", _database);
        _rest.Open();
        _ws = Create(server, "ws", _database);
        _ws.Open();

        // 对照：/rest/ws JSON 协议
        _wsRest = Create(server, "ws", _database, "rest");
        _wsRest.Open();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _rest.TryDispose();
        _ws.TryDispose();
        _wsRest.TryDispose();

        if (_database.IsNullOrEmpty()) return;

        try
        {
            var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER")!;
            using var connection = Create(server, "http", null);
            connection.Open();
            Execute(connection, $"DROP DATABASE IF EXISTS {_database}");
        }
        catch
        {
            // 清理失败不影响基准结论
        }
    }

    [Benchmark(Baseline = true, Description = "REST SELECT 1")]
    public Object? Select1_Rest() => Scalar(_rest, "SELECT 1");

    [Benchmark(Description = "WS SELECT 1")]
    public Object? Select1_WebSocket() => Scalar(_ws, "SELECT 1");

    [Benchmark(Description = "WS(rest) SELECT 1")]
    public Object? Select1_WebSocketRest() => Scalar(_wsRest, "SELECT 1");

    [Benchmark(Description = "REST 读取 10000 行")]
    public Int32 Query10k_Rest() => ReadAll(_rest, "SELECT ts, v FROM t_small");

    [Benchmark(Description = "WS 读取 10000 行")]
    public Int32 Query10k_WebSocket() => ReadAll(_ws, "SELECT ts, v FROM t_small");

    [Benchmark(Description = "WS(rest) 读取 10000 行")]
    public Int32 Query10k_WebSocketRest() => ReadAll(_wsRest, "SELECT ts, v FROM t_small");

    [Benchmark(Description = "REST 单行写入")]
    public Int32 Insert1_Rest() => Insert(_rest, 1);

    [Benchmark(Description = "WS 单行写入")]
    public Int32 Insert1_WebSocket() => Insert(_ws, 1);

    [Benchmark(Description = "REST 批量写入 100 行")]
    public Int32 Insert100_Rest() => Insert(_rest, 100);

    [Benchmark(Description = "WS 批量写入 100 行")]
    public Int32 Insert100_WebSocket() => Insert(_ws, 100);

    private Int32 Insert(TDengineConnection connection, Int32 count)
    {
        var builder = new StringBuilder("INSERT INTO t_write VALUES ");
        for (var i = 0; i < count; i++)
        {
            var id = Interlocked.Increment(ref _id);
            var ts = new DateTime(2027, 1, 1).AddMilliseconds(id).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            builder.Append($"('{ts}', {id}) ");
        }

        using var command = connection.CreateCommand();
        command.CommandText = builder.ToString();
        command.CommandTimeout = 60;
        return command.ExecuteNonQuery();
    }

    private static Object? Scalar(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        return command.ExecuteScalar();
    }

    private static Int32 ReadAll(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        using var reader = command.ExecuteReader();

        var count = 0;
        while (reader.Read()) count++;
        return count;
    }

    private static void Execute(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        command.ExecuteNonQuery();
    }

    private static TDengineConnection Create(String server, String scheme, String? database, String? wsProtocol = null)
    {
        var uri = new Uri(server);
        var builder = new UriBuilder(uri) { Scheme = scheme, Path = String.Empty, Query = String.Empty, Fragment = String.Empty };

        return new TDengineConnection(new TDengineConnectionStringBuilder
        {
            Server = builder.Uri.ToString().TrimEnd('/'),
            Database = database ?? String.Empty,
            Username = "root",
            Password = "taosdata",
            Timeout = 30,
            CommandTimeout = 60,
        }.ConnectionString);
    }
}
