using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace Benchmark;

/// <summary>真实 TDengine 服务端基准：面向海量时序数据的写入与查询</summary>
/// <remarks>
/// 需要设置环境变量 <c>TDENGINE_SERVER</c>，例如 <c>http://127.0.0.1:6041</c>。
/// 数据集为 100 万行宽表（时间戳 + 整型 + 浮点 + 字符串），写入用独立表。
/// </remarks>
[MemoryDiagnoser]
[ShortRunJob]
public class ServerBenchmarks
{
    private const Int32 Rows = 1_000_000;
    private const Int32 BatchSize = 5000;

    private String _server = String.Empty;
    private TDengineConnection _rest = null!;
    private TDengineConnection _ws = null!;
    private String _database = String.Empty;
    private DateTime _point;
    private Int64 _id;

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
        if (server.IsNullOrWhiteSpace()) throw new InvalidOperationException("请先设置 TDENGINE_SERVER，例如 http://127.0.0.1:6041");

        _server = server;
        _database = "nl_bench_" + Guid.NewGuid().ToString("N")[..8];
        _point = new DateTime(2026, 1, 1).AddSeconds(Rows / 2);

        using (var connection = Create(server, "http", null))
        {
            connection.Open();
            Execute(connection, $"CREATE DATABASE IF NOT EXISTS {_database}");
        }

        using (var connection = Create(server, "http", _database))
        {
            connection.Open();
            Execute(connection, "CREATE TABLE IF NOT EXISTS t_big (ts TIMESTAMP, v INT, temp DOUBLE, name NCHAR(16))");
            Execute(connection, "CREATE TABLE IF NOT EXISTS t_write (ts TIMESTAMP, v INT)");

            // 100 万行数据用多行 VALUES 批量灌入
            for (var offset = 0; offset < Rows; offset += BatchSize)
            {
                var builder = new StringBuilder(BatchSize * 48);
                builder.Append("INSERT INTO t_big VALUES ");
                for (var i = offset; i < offset + BatchSize; i++)
                {
                    if (i > offset) builder.Append(' ');
                    var ts = new DateTime(2026, 1, 1).AddSeconds(i).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                    builder.Append($"('{ts}', {i}, {i * 0.5}, 'dev{i % 100}')");
                }
                Execute(connection, builder.ToString());
            }
        }

        _rest = Create(server, "http", _database);
        _rest.Open();
        _ws = Create(server, "ws", _database);
        _ws.Open();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _rest.TryDispose();
        _ws.TryDispose();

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

    // 写入：单行 / 100 行 / 1000 行

    [Benchmark(Baseline = true, Description = "REST 写入 1 行")]
    public Int32 Insert1_Rest() => Insert(_rest, 1, "t_write");

    [Benchmark(Description = "WS 写入 1 行")]
    public Int32 Insert1_WebSocket() => Insert(_ws, 1, "t_write");

    [Benchmark(Description = "REST 写入 100 行")]
    public Int32 Insert100_Rest() => Insert(_rest, 100, "t_write");

    [Benchmark(Description = "WS 写入 100 行")]
    public Int32 Insert100_WebSocket() => Insert(_ws, 100, "t_write");

    [Benchmark(Description = "REST 写入 1000 行")]
    public Int32 Insert1000_Rest() => Insert(_rest, 1000, "t_write");

    [Benchmark(Description = "WS 写入 1000 行")]
    public Int32 Insert1000_WebSocket() => Insert(_ws, 1000, "t_write");

    // 查询：点查 / 范围扫描 / 聚合 / 时间窗口

    [Benchmark(Description = "WS 写入 1000 行（Schemaless）")]
    public Int32 Insert1000_Schemaless() => InsertSchemaless(_ws, 1000);

    [Benchmark(Description = "REST 点查")]
    public Object? Point_Rest() => Scalar(_rest, $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'");

    [Benchmark(Description = "WS 点查")]
    public Object? Point_WebSocket() => Scalar(_ws, $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'");

    [Benchmark(Description = "REST 建连后点查")]
    public Object? PointPerConnection_Rest() => ScalarAndClose(NewConnection("http"), PointSql());

    [Benchmark(Description = "WS 建连后点查")]
    public Object? PointPerConnection_WebSocket() => ScalarAndClose(NewConnection("ws"), PointSql());

    [Benchmark(Description = "REST 扫描 1 万行")]
    public Int32 Scan10k_Rest() => Scan(_rest, 10000);

    [Benchmark(Description = "WS 扫描 1 万行")]
    public Int32 Scan10k_WebSocket() => Scan(_ws, 10000);

    [Benchmark(Description = "REST 扫描 10 万行")]
    public Int32 Scan100k_Rest() => Scan(_rest, 100000);

    [Benchmark(Description = "WS 扫描 10 万行")]
    public Int32 Scan100k_WebSocket() => Scan(_ws, 100000);

    [Benchmark(Description = "WS 扫描 100 万行")]
    public Int32 Scan1M_WebSocket() => Scan(_ws, 0);

    [Benchmark(Description = "REST 读全列 10 万行")]
    public Int32 ScanAll100k_Rest() => ScanAll(_rest, 100000);

    [Benchmark(Description = "WS 读全列 10 万行")]
    public Int32 ScanAll100k_WebSocket() => ScanAll(_ws, 100000);

    [Benchmark(Description = "WS 极简查询 SELECT SERVER_VERSION()")]
    public Object? Trivial_WebSocket() => Scalar(_ws, "SELECT SERVER_VERSION()");

    [Benchmark(Description = "WS 极简查询（无命令超时）")]
    public Object? Trivial_WebSocket_NoTimeout() => ScalarNoTimeout(_ws, "SELECT SERVER_VERSION()");

    [Benchmark(Description = "REST Fill 点查")]
    public Int32 FillPoint_Rest() => Fill(_rest, PointSql());

    [Benchmark(Description = "WS Fill 点查")]
    public Int32 FillPoint_WebSocket() => Fill(_ws, PointSql());

    [Benchmark(Description = "WS Fill 1 万行")]
    public Int32 Fill10k_WebSocket() => Fill(_ws, "SELECT ts, v, temp, name FROM t_big LIMIT 10000");

    [Benchmark(Description = "REST 聚合 100 万行")]
    public Int32 Aggregate_Rest() => Aggregate(_rest);

    [Benchmark(Description = "WS 聚合 100 万行")]
    public Int32 Aggregate_WebSocket() => Aggregate(_ws);

    [Benchmark(Description = "REST 时间窗口 100 万行")]
    public Int32 Interval_Rest() => Interval(_rest);

    [Benchmark(Description = "WS 时间窗口 100 万行")]
    public Int32 Interval_WebSocket() => Interval(_ws);

    private Int32 Insert(TDengineConnection connection, Int32 count, String table)
    {
        var builder = new StringBuilder(count * 48);
        builder.Append("INSERT INTO ").Append(table).Append(" VALUES ");
        for (var i = 0; i < count; i++)
        {
            if (i > 0) builder.Append(' ');
            var id = Interlocked.Increment(ref _id);
            var ts = new DateTime(2027, 1, 1).AddMilliseconds(id).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            builder.Append($"('{ts}', {id})");
        }

        return ExecuteNonQuery(connection, builder.ToString());
    }

    /// <summary>行协议写入：measurement,tag=value field=value timestamp</summary>
    private Int32 InsertSchemaless(TDengineConnection connection, Int32 count)
    {
        var builder = new StringBuilder(count * 48);
        for (var i = 0; i < count; i++)
        {
            if (i > 0) builder.Append('\n');
            var id = Interlocked.Increment(ref _id);
            builder.Append("nl_st,dev=d1 v=").Append(id).Append("i ").Append(1700000000000L + id);
        }

        connection.WriteSchemalessAsync(builder.ToString()).GetAwaiter().GetResult();

        return count;
    }

    /// <summary>点查 SQL</summary>
    private String PointSql() => $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'";

    /// <summary>每条命令新建连接（ADO.NET 常规用法，XCode 的 DbSession 即如此）</summary>
    private TDengineConnection NewConnection(String scheme)
    {
        var connection = Create(_server, scheme, _database);
        connection.Open();

        return connection;
    }

    /// <summary>点查并释放连接</summary>
    private static Object? ScalarAndClose(TDengineConnection connection, String sql)
    {
        using (connection)
        using (var command = connection.CreateCommand())
        {
            command.CommandText = sql;
            command.CommandTimeout = 300;

            return command.ExecuteScalar();
        }
    }

    /// <summary>不设命令超时的标量查询，用于区分 CTS/定时器开销</summary>
    private static Object? ScalarNoTimeout(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 0;

        return command.ExecuteScalar();
    }

    /// <summary>用 DbDataAdapter.Fill 物化成 DataTable（XCode 的 DbSession 取数方式）</summary>
    private static Int32 Fill(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;

        using var adapter = TDengineFactory.Instance.CreateDataAdapter();
        adapter!.SelectCommand = command;

        var table = new System.Data.DataTable();
        adapter.Fill(table);

        return table.Rows.Count;
    }

    /// <summary>逐列读取全部列（实体映射的典型取数方式）</summary>
    private static Int32 ScanAll(TDengineConnection connection, Int32 limit)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT ts, v, temp, name FROM t_big LIMIT {limit}";
        command.CommandTimeout = 300;
        using var reader = command.ExecuteReader();

        var count = 0;
        var sum = 0L;
        while (reader.Read())
        {
            sum += reader.GetDateTime(0).Ticks;
            sum += reader.GetInt32(1);
            sum += (Int64)reader.GetDouble(2);
            sum += reader.GetString(3).Length;
            count++;
        }

        return count + (sum == Int64.MinValue ? 1 : 0);
    }

    /// <summary>扫描至多指定行数并累加整型列，limit 为 0 表示全表</summary>
    private static Int32 Scan(TDengineConnection connection, Int32 limit)
    {
        var sql = limit > 0
            ? $"SELECT ts, v, temp, name FROM t_big LIMIT {limit}"
            : "SELECT ts, v, temp, name FROM t_big";

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        using var reader = command.ExecuteReader();

        var count = 0;
        var sum = 0L;
        while (reader.Read())
        {
            sum += reader.GetInt32(1);
            count++;
        }

        return count + (sum == Int64.MinValue ? 1 : 0);
    }

    private static Int32 Aggregate(TDengineConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*), AVG(temp), MAX(v) FROM t_big";
        command.CommandTimeout = 300;
        using var reader = command.ExecuteReader();

        var rows = 0;
        while (reader.Read()) rows++;
        return rows;
    }

    private static Int32 Interval(TDengineConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT _wstart, AVG(temp), MAX(v) FROM t_big INTERVAL(1h)";
        command.CommandTimeout = 300;
        using var reader = command.ExecuteReader();

        var rows = 0;
        while (reader.Read()) rows++;
        return rows;
    }

    private static Object? Scalar(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        return command.ExecuteScalar();
    }

    private static Int32 ExecuteNonQuery(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        return command.ExecuteNonQuery();
    }

    private static void Execute(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        command.ExecuteNonQuery();
    }

    private static TDengineConnection Create(String server, String scheme, String? database)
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
            CommandTimeout = 300,
        }.ConnectionString);
    }
}