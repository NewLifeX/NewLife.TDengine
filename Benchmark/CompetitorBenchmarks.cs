using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;
using Official = TDengine.Data.Client;

namespace Benchmark;

/// <summary>与官方 C# 连接器的同机对比：海量时序数据的写入与查询</summary>
/// <remarks>
/// 两侧在同一进程内交替执行，连同一个服务端、同一个库表、同一批 SQL；
/// 官方连接器用 <c>protocol=WebSocket</c>（走 <c>/ws</c> 二进制协议），与本项目默认协议一致。
/// </remarks>
[MemoryDiagnoser]
[ShortRunJob]
public class CompetitorBenchmarks
{
    private const Int32 Rows = 1_000_000;
    private const Int32 BatchSize = 5000;

    private TDengineConnection _newWs = null!;
    private Official.TDengineConnection _officialWs = null!;
    private String _database = String.Empty;
    private String _connectionString = String.Empty;
    private String _officialConnectionString = String.Empty;
    private DateTime _point;
    private Int64 _id;

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
        if (server.IsNullOrWhiteSpace()) throw new InvalidOperationException("请先设置 TDENGINE_SERVER，例如 http://127.0.0.1:6041");

        var uri = new Uri(server);
        _database = "nl_comp_" + Guid.NewGuid().ToString("N")[..8];
        _point = new DateTime(2026, 1, 1).AddSeconds(Rows / 2);

        using (var connection = new TDengineConnection(new TDengineConnectionStringBuilder
        {
            Server = server,
            Username = "root",
            Password = "taosdata",
            CommandTimeout = 300,
        }.ConnectionString))
        {
            connection.Open();
            Execute(connection, $"CREATE DATABASE IF NOT EXISTS {_database}");
        }

        using (var connection = new TDengineConnection(new TDengineConnectionStringBuilder
        {
            Server = server,
            Database = _database,
            Username = "root",
            Password = "taosdata",
            CommandTimeout = 300,
        }.ConnectionString))
        {
            connection.Open();
            Execute(connection, "CREATE TABLE IF NOT EXISTS t_big (ts TIMESTAMP, v INT, temp DOUBLE, name NCHAR(16))");
            Execute(connection, "CREATE TABLE IF NOT EXISTS t_write (ts TIMESTAMP, v INT)");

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

        _newWs = CreateWs(server, _database);
        _newWs.Open();
        _connectionString = _newWs.ConnectionString;
        _officialConnectionString = $"host={uri.Host};port={(uri.Port > 0 ? uri.Port : 6041)};username=root;password=taosdata;db={_database};protocol=WebSocket";

        var host = uri.Host;
        var port = uri.Port > 0 ? uri.Port : 6041;
        _officialWs = new Official.TDengineConnection($"host={host};port={port};username=root;password=taosdata;db={_database};protocol=WebSocket");
        _officialWs.Open();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _newWs.TryDispose();
        _officialWs.TryDispose();

        if (_database.IsNullOrEmpty()) return;

        try
        {
            var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER")!;
            using var connection = new TDengineConnection(new TDengineConnectionStringBuilder
            {
                Server = server,
                Username = "root",
                Password = "taosdata",
                CommandTimeout = 300,
            }.ConnectionString);
            connection.Open();
            Execute(connection, $"DROP DATABASE IF EXISTS {_database}");
        }
        catch
        {
            // 清理失败不影响基准结论
        }
    }

    // 写入

    [Benchmark(Baseline = true, Description = "NewLife 写入 1 行")]
    public Int32 Insert1_NewLife() => Insert(_newWs, 1, "t_write");

    [Benchmark(Description = "官方 写入 1 行")]
    public Int32 Insert1_Official() => InsertOfficial(_officialWs, 1, "t_write");

    [Benchmark(Description = "NewLife 写入 100 行")]
    public Int32 Insert100_NewLife() => Insert(_newWs, 100, "t_write");

    [Benchmark(Description = "官方 写入 100 行")]
    public Int32 Insert100_Official() => InsertOfficial(_officialWs, 100, "t_write");

    [Benchmark(Description = "NewLife 写入 1000 行")]
    public Int32 Insert1000_NewLife() => Insert(_newWs, 1000, "t_write");

    [Benchmark(Description = "官方 写入 1000 行")]
    public Int32 Insert1000_Official() => InsertOfficial(_officialWs, 1000, "t_write");

    // 查询

    [Benchmark(Description = "NewLife 点查")]
    public Object? Point_NewLife() => Scalar(_newWs, $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'");

    [Benchmark(Description = "官方 点查")]
    public Object? Point_Official() => ScalarOfficial(_officialWs, $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'");

    [Benchmark(Description = "NewLife 扫描 1 万行")]
    public Int32 Scan10k_NewLife() => Scan(_newWs, 10000);

    [Benchmark(Description = "官方 扫描 1 万行")]
    public Int32 Scan10k_Official() => ScanOfficial(_officialWs, 10000);

    [Benchmark(Description = "NewLife 扫描 10 万行")]
    public Int32 Scan100k_NewLife() => Scan(_newWs, 100000);

    [Benchmark(Description = "官方 扫描 10 万行")]
    public Int32 Scan100k_Official() => ScanOfficial(_officialWs, 100000);

    [Benchmark(Description = "NewLife 建连后点查")]
    public Object? PointPerConnection_NewLife() => ScalarPerConnection();

    [Benchmark(Description = "官方 建连后点查")]
    public Object? PointPerConnection_Official() => ScalarPerConnectionOfficial();

    [Benchmark(Description = "NewLife 读全列 10 万行")]
    public Int32 ScanAll_NewLife() => ScanAll(_newWs, 100000);

    [Benchmark(Description = "官方 读全列 10 万行")]
    public Int32 ScanAll_Official() => ScanAllOfficial(_officialWs, 100000);

    [Benchmark(Description = "NewLife 扫描 100 万行")]
    public Int32 Scan1M_NewLife() => Scan(_newWs, 0);

    [Benchmark(Description = "官方 扫描 100 万行")]
    public Int32 Scan1M_Official() => ScanOfficial(_officialWs, 0);

    [Benchmark(Description = "NewLife 聚合 100 万行")]
    public Int32 Aggregate_NewLife() => Aggregate(_newWs);

    [Benchmark(Description = "官方 聚合 100 万行")]
    public Int32 Aggregate_Official() => AggregateOfficial(_officialWs);

    [Benchmark(Description = "NewLife 时间窗口 100 万行")]
    public Int32 Interval_NewLife() => Interval(_newWs);

    [Benchmark(Description = "官方 时间窗口 100 万行")]
    public Int32 Interval_Official() => IntervalOfficial(_officialWs);

    private static String BuildInsert(Int32 count, String table, ref Int64 id)
    {
        var builder = new StringBuilder(count * 48);
        builder.Append("INSERT INTO ").Append(table).Append(" VALUES ");
        for (var i = 0; i < count; i++)
        {
            if (i > 0) builder.Append(' ');
            var value = Interlocked.Increment(ref id);
            var ts = new DateTime(2027, 1, 1).AddMilliseconds(value).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            builder.Append($"('{ts}', {value})");
        }

        return builder.ToString();
    }

    private Int32 Insert(TDengineConnection connection, Int32 count, String table) => ExecuteNonQuery(connection, BuildInsert(count, table, ref _id));

    private Int32 InsertOfficial(Official.TDengineConnection connection, Int32 count, String table) => ExecuteNonQueryOfficial(connection, BuildInsert(count, table, ref _id));

    private static String ScanSql(Int32 limit) => limit > 0
        ? $"SELECT ts, v, temp, name FROM t_big LIMIT {limit}"
        : "SELECT ts, v, temp, name FROM t_big";

    private static Int32 Scan(TDengineConnection connection, Int32 limit)
    {
        using var command = connection.CreateCommand();
        command.CommandText = ScanSql(limit);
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

    private static Int32 ScanAllOfficial(Official.TDengineConnection connection, Int32 limit)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT ts, v, temp, name FROM t_big LIMIT {limit}";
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

    private static Int32 ScanOfficial(Official.TDengineConnection connection, Int32 limit)
    {
        using var command = connection.CreateCommand();
        command.CommandText = ScanSql(limit);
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

    private static Int32 Aggregate(TDengineConnection connection) => CountRows(connection, "SELECT COUNT(*), AVG(temp), MAX(v) FROM t_big");

    private static Int32 AggregateOfficial(Official.TDengineConnection connection) => CountRowsOfficial(connection, "SELECT COUNT(*), AVG(temp), MAX(v) FROM t_big");

    private static Int32 Interval(TDengineConnection connection) => CountRows(connection, "SELECT _wstart, AVG(temp), MAX(v) FROM t_big INTERVAL(1h)");

    private static Int32 IntervalOfficial(Official.TDengineConnection connection) => CountRowsOfficial(connection, "SELECT _wstart, AVG(temp), MAX(v) FROM t_big INTERVAL(1h)");

    private static Int32 CountRows(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        using var reader = command.ExecuteReader();

        var rows = 0;
        while (reader.Read()) rows++;
        return rows;
    }

    private static Int32 CountRowsOfficial(Official.TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();

        var rows = 0;
        while (reader.Read()) rows++;
        return rows;
    }

    /// <summary>每条命令新建连接后点查（ADO.NET 常规用法）</summary>
    private Object? ScalarPerConnection()
    {
        using var connection = new TDengineConnection(_connectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'";
        command.CommandTimeout = 300;

        return command.ExecuteScalar();
    }

    private Object? ScalarPerConnectionOfficial()
    {
        using var connection = new Official.TDengineConnection(_officialConnectionString);
        connection.Open();

        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT v FROM t_big WHERE ts = '{_point:yyyy-MM-dd HH:mm:ss.fff}'";

        return command.ExecuteScalar();
    }

    private static Object? Scalar(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        return command.ExecuteScalar();
    }

    private static Object? ScalarOfficial(Official.TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static Int32 ExecuteNonQuery(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        return command.ExecuteNonQuery();
    }

    private static Int32 ExecuteNonQueryOfficial(Official.TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteNonQuery();
    }

    private static void Execute(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 300;
        command.ExecuteNonQuery();
    }

    private static TDengineConnection CreateWs(String server, String database)
    {
        var uri = new Uri(server);
        var builder = new UriBuilder(uri) { Scheme = "ws", Path = String.Empty, Query = String.Empty, Fragment = String.Empty };

        return new TDengineConnection(new TDengineConnectionStringBuilder
        {
            Server = builder.Uri.ToString().TrimEnd('/'),
            Database = database,
            Username = "root",
            Password = "taosdata",
            Timeout = 30,
            CommandTimeout = 300,
        }.ConnectionString);
    }
}
