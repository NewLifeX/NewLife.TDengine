using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;
using Official = TDengine.Data.Client;

namespace Benchmark;

/// <summary>并发场景对比：多连接同时写入与点查</summary>
/// <remarks>
/// 串行基准只能反映单连接延迟，真实“海量时序”场景是多连接并发。
/// 这里每个线程独占一条连接，用启动栅栏保证同时开跑，两侧在同一进程、同一库表交替执行。
/// </remarks>
[MemoryDiagnoser]
[ShortRunJob]
public class ConcurrencyBenchmarks
{
    private const Int32 Threads = 8;
    private const Int32 Rows = 200_000;
    private const Int32 BatchSize = 5000;
    private const Int32 PointQueriesPerThread = 100;
    private const Int32 InsertBatchesPerThread = 10;
    private const Int32 InsertRowsPerBatch = 1000;

    private TDengineConnection[] _newWs = [];
    private Official.TDengineConnection[] _officialWs = [];
    private String _database = String.Empty;
    private DateTime[] _points = [];
    private Int64 _id;

    [GlobalSetup]
    public void Setup()
    {
        var server = Environment.GetEnvironmentVariable("TDENGINE_SERVER");
        if (server.IsNullOrWhiteSpace()) throw new InvalidOperationException("请先设置 TDENGINE_SERVER，例如 http://127.0.0.1:6041");

        _database = "nl_conc_" + Guid.NewGuid().ToString("N")[..8];
        _points = new DateTime[Threads];
        for (var i = 0; i < Threads; i++) _points[i] = new DateTime(2026, 1, 1).AddSeconds((Rows / (Threads + 1)) * (i + 1));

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

        var uri = new Uri(server);
        var host = uri.Host;
        var port = uri.Port > 0 ? uri.Port : 6041;

        _newWs = new TDengineConnection[Threads];
        _officialWs = new Official.TDengineConnection[Threads];
        for (var i = 0; i < Threads; i++)
        {
            _newWs[i] = new TDengineConnection(new TDengineConnectionStringBuilder
            {
                Server = server,
                Database = _database,
                Username = "root",
                Password = "taosdata",
                CommandTimeout = 300,
            }.ConnectionString);
            _newWs[i].Open();

            _officialWs[i] = new Official.TDengineConnection($"host={host};port={port};username=root;password=taosdata;db={_database};protocol=WebSocket");
            _officialWs[i].Open();
        }
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        foreach (var connection in _newWs) connection.TryDispose();
        foreach (var connection in _officialWs) connection.TryDispose();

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

    [Benchmark(Description = "NewLife 8 并发点查")]
    public Int64 Point_NewLife() => RunParallel(i =>
    {
        var sum = 0L;
        for (var n = 0; n < PointQueriesPerThread; n++)
        {
            var ts = _points[i].AddSeconds(-n % 600).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            sum += Convert.ToInt64(Scalar(_newWs[i], $"SELECT v FROM t_big WHERE ts = '{ts}'"), CultureInfo.InvariantCulture);
        }

        return sum;
    });

    [Benchmark(Description = "官方 8 并发点查")]
    public Int64 Point_Official() => RunParallel(i =>
    {
        var sum = 0L;
        for (var n = 0; n < PointQueriesPerThread; n++)
        {
            var ts = _points[i].AddSeconds(-n % 600).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            sum += Convert.ToInt64(ScalarOfficial(_officialWs[i], $"SELECT v FROM t_big WHERE ts = '{ts}'"), CultureInfo.InvariantCulture);
        }

        return sum;
    });

    [Benchmark(Description = "NewLife 8 并发写入 1000 行")]
    public Int64 Insert_NewLife() => RunParallel(i =>
    {
        var sum = 0L;
        for (var n = 0; n < InsertBatchesPerThread; n++)
        {
            var id = Interlocked.Add(ref _id, InsertRowsPerBatch);
            sum += ExecuteNonQuery(_newWs[i], BuildInsert(InsertRowsPerBatch, "t_write", id - InsertRowsPerBatch));
        }

        return sum;
    });

    [Benchmark(Description = "官方 8 并发写入 1000 行")]
    public Int64 Insert_Official() => RunParallel(i =>
    {
        var sum = 0L;
        for (var n = 0; n < InsertBatchesPerThread; n++)
        {
            var id = Interlocked.Add(ref _id, InsertRowsPerBatch);
            sum += ExecuteNonQueryOfficial(_officialWs[i], BuildInsert(InsertRowsPerBatch, "t_write", id - InsertRowsPerBatch));
        }

        return sum;
    });

    /// <summary>用启动栅栏让所有线程同时开跑，返回各线程结果之和</summary>
    private static Int64 RunParallel(Func<Int32, Int64> body)
    {
        var results = new Int64[Threads];
        var errors = new Exception?[Threads];
        using var gate = new ManualResetEventSlim(false);
        var threads = new Thread[Threads];
        for (var i = 0; i < Threads; i++)
        {
            var index = i;
            threads[i] = new Thread(() =>
            {
                gate.Wait();
                try
                {
                    results[index] = body(index);
                }
                catch (Exception ex)
                {
                    errors[index] = ex;
                }
            })
            { IsBackground = true };
            threads[i].Start();
        }

        gate.Set();
        foreach (var thread in threads) thread.Join();

        foreach (var error in errors)
            if (error != null) throw new InvalidOperationException("并发基准执行失败", error);

        var sum = 0L;
        foreach (var value in results) sum += value;

        return sum;
    }

    private static String BuildInsert(Int32 count, String table, Int64 start)
    {
        var builder = new StringBuilder(count * 48);
        builder.Append("INSERT INTO ").Append(table).Append(" VALUES ");
        for (var i = 0; i < count; i++)
        {
            if (i > 0) builder.Append(' ');
            var value = start + i;
            var ts = new DateTime(2027, 1, 1).AddMilliseconds(value).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
            builder.Append($"('{ts}', {value})");
        }

        return builder.ToString();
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
}
