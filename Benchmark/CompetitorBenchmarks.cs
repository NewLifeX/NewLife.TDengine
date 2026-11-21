using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;
using Official = TDengine.Data.Client;

namespace Benchmark;

/// <summary>竞品对比基准：NewLife.TDengine 与官方 TDengine.Connector 在 WebSocket 上的同机对比</summary>
/// <remarks>
/// 两侧使用同一个服务端、同一个库表与同一批 SQL，连接在 <see cref="Setup"/> 中打开，基准方法内不含连接建立。
/// 官方驱动 WebSocket 走 <c>/ws</c> 的二进制查询协议，本项目走 <c>/rest/ws</c> 的 JSON + 二进制块协议，
/// 协议差异本身包含在结果里，因此对比结论只描述“开箱默认配置下的整体表现”。
/// 需要设置环境变量 <c>TDENGINE_SERVER</c>，例如 <c>http://127.0.0.1:6041</c>。
/// </remarks>
[MemoryDiagnoser]
[ShortRunJob]
public class CompetitorBenchmarks
{
    private static Int64 _id;

    private TDengineConnection _newWs = null!;
    private Official.TDengineConnection _officialWs = null!;
    private String _database = String.Empty;

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
        if (server.IsNullOrWhiteSpace()) throw new InvalidOperationException("请先设置 TDENGINE_SERVER，例如 http://127.0.0.1:6041");

        var uri = new Uri(server);
        var host = uri.Host;
        var port = uri.IsDefaultPort ? 6041 : uri.Port;
        _database = "nl_cmp_" + Guid.NewGuid().ToString("N")[..8];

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

        _newWs = Create(server, "ws", _database);
        _newWs.Open();

        _officialWs = new Official.TDengineConnection(
            $"host={host};port={port};username=root;password=taosdata;db={_database};protocol=WebSocket");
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
            using var connection = Create(server, "http", null);
            connection.Open();
            Execute(connection, $"DROP DATABASE IF EXISTS {_database}");
        }
        catch
        {
            // 清理失败不影响基准结论
        }
    }

    [Benchmark(Baseline = true, Description = "NewLife WS SELECT 1")]
    public Object? Select1_NewLife() => Scalar(_newWs, "SELECT 1");

    [Benchmark(Description = "官方 WS SELECT 1")]
    public Object? Select1_Official() => ScalarOfficial(_officialWs, "SELECT 1");

    [Benchmark(Description = "NewLife WS 读取 10000 行")]
    public Int32 Query10k_NewLife() => ReadAll(_newWs, "SELECT ts, v FROM t_small");

    [Benchmark(Description = "官方 WS 读取 10000 行")]
    public Int32 Query10k_Official() => ReadAllOfficial(_officialWs, "SELECT ts, v FROM t_small");

    [Benchmark(Description = "NewLife WS 单行写入")]
    public Int32 Insert1_NewLife() => Insert(_newWs, 1);

    [Benchmark(Description = "官方 WS 单行写入")]
    public Int32 Insert1_Official() => InsertOfficial(_officialWs, 1);

    [Benchmark(Description = "NewLife WS 批量写入 100 行")]
    public Int32 Insert100_NewLife() => Insert(_newWs, 100);

    [Benchmark(Description = "官方 WS 批量写入 100 行")]
    public Int32 Insert100_Official() => InsertOfficial(_officialWs, 100);

    private static String BuildInsert(Int32 count)
    {
        var builder = new StringBuilder("INSERT INTO t_write VALUES ");
        for (var i = 0; i < count; i++)
        {
            var id = Interlocked.Increment(ref _id);
            var ts = new DateTime(2027, 1, 1).AddMilliseconds(id).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            builder.Append($"('{ts}', {id}) ");
        }

        return builder.ToString();
    }

    private Int32 Insert(TDengineConnection connection, Int32 count) => ExecuteNonQuery(connection, BuildInsert(count));

    private static Int32 InsertOfficial(Official.TDengineConnection connection, Int32 count) => ExecuteNonQueryOfficial(connection, BuildInsert(count));

    private static Object? Scalar(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        return command.ExecuteScalar();
    }

    private static Object? ScalarOfficial(Official.TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    private static Int32 ReadAll(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        using var reader = command.ExecuteReader();

        var total = 0;
        while (reader.Read()) total += reader.GetInt32(1);
        return total;
    }

    private static Int32 ReadAllOfficial(Official.TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();

        var total = 0;
        while (reader.Read()) total += reader.GetInt32(1);
        return total;
    }

    private static Int32 ExecuteNonQuery(TDengineConnection connection, String sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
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
        command.CommandTimeout = 60;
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
            CommandTimeout = 60,
        }.ConnectionString);
    }
}
