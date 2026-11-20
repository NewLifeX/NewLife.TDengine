using System.Data;
using System.Globalization;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>真实 TDengine 服务端功能测试</summary>
/// <remarks>
/// 设置环境变量 <c>TDENGINE_SERVER</c>（例如 <c>http://127.0.0.1:6041</c>）后执行；
/// 未设置时跳过，保证无服务端环境仍可运行单元测试。REST 与 WebSocket 复用同一 taosAdapter 端口。
/// </remarks>
[Trait("Category", "RealServer")]
public class RealServerTests
{
    private static String? Server => Environment.GetEnvironmentVariable("TDENGINE_SERVER");

    private static Boolean Enabled => !Server.IsNullOrWhiteSpace();

    public static TheoryData<String> Transports => new() { "http", "ws" };

    #region 连接
    [Fact]
    public async Task Rest_OpenAndVersion()
    {
        if (!Enabled) return;

        using var connection = NewConnection("http", null);
        await connection.OpenAsync();

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Equal(TdConnectionMode.Rest, connection.Builder.Mode);
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", connection.ServerVersion);
        Assert.Equal("root", connection.Builder.Username);
    }

    [Fact]
    public async Task WebSocket_OpenAndVersion()
    {
        if (!Enabled) return;

        using var connection = NewConnection("ws", null);
        await connection.OpenAsync();

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Equal(TdConnectionMode.WebSocket, connection.Builder.Mode);
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", connection.ServerVersion);
    }
    #endregion

    #region 建库建表与 CRUD
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Crud_RoundTrip(String scheme)
    {
        if (!Enabled) return;

        var db = NewDatabase();
        try
        {
            await Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = NewConnection(scheme, db);
            await connection.OpenAsync();

            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE STABLE IF NOT EXISTS meters (ts TIMESTAMP, current FLOAT, voltage INT, phase FLOAT) TAGS (location BINARY(64), groupId INT)";
            await command.ExecuteNonQueryAsync();

            command.CommandText = $"INSERT INTO d1001 USING meters TAGS('Beijing', 1) VALUES ('2026-11-20 10:00:00.123', 10.3, 219, 0.31)";
            var affected = await command.ExecuteNonQueryAsync();
            Assert.Equal(1, affected);

            command.CommandText = "INSERT INTO d1002 USING meters TAGS('Shanghai', 2) VALUES ('2026-11-20 10:00:01.123', 10.6, 221, 0.32) ('2026-11-20 10:00:02.123', 10.9, 223, 0.33)";
            Assert.Equal(2, await command.ExecuteNonQueryAsync());

            command.CommandText = "SELECT ts, current, voltage, phase FROM meters WHERE location = 'Beijing'";
            using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.True(await reader.ReadAsync());
                Assert.Equal("2026-11-20 10:00:00.123", reader.GetDateTime(0).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
                Assert.Equal(10.3f, reader.GetFloat(1));
                Assert.Equal(219, reader.GetInt32(2));
                Assert.Equal(0.31f, reader.GetFloat(3));
                Assert.False(await reader.ReadAsync());
            }

            command.CommandText = "SELECT COUNT(*) FROM meters";
            var count = Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            Assert.Equal(3, count);

            command.CommandText = "DROP STABLE IF EXISTS meters";
            await command.ExecuteNonQueryAsync();
        }
        finally
        {
            await DropDatabase(scheme, db);
        }
    }
    #endregion

    #region 数据类型
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task DataTypes_RoundTrip(String scheme)
    {
        if (!Enabled) return;

        var db = NewDatabase();
        try
        {
            await Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t_types (ts TIMESTAMP, c_bool BOOL, c_ti TINYINT, c_si SMALLINT, c_i INT, c_bi BIGINT, " +
                "c_uti TINYINT UNSIGNED, c_usi SMALLINT UNSIGNED, c_ui INT UNSIGNED, c_ubi BIGINT UNSIGNED, " +
                "c_f FLOAT, c_d DOUBLE, c_dec DECIMAL(18, 4), c_bin BINARY(32), c_nchar NCHAR(32))";
            await command.ExecuteNonQueryAsync();

            command.CommandText = "INSERT INTO t_types VALUES (" +
                "'2026-11-20 12:34:56.789', true, -8, -1600, -32000, -6400000, " +
                "200, 60000, 4000000000, 9223372036854775807, " +
                "1.5, 3.141592653589793, 12345.6789, 'hello', '中文测试')";
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            command.CommandText = "SELECT * FROM t_types";
            using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());

            Assert.Equal("2026-11-20 12:34:56.789", reader.GetDateTime(0).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            Assert.True(reader.GetBoolean(1));
            Assert.Equal((SByte)(-8), reader.GetValue(2));
            Assert.Equal((Int16)(-1600), reader.GetValue(3));
            Assert.Equal(-32000, reader.GetValue(4));
            Assert.Equal(-6400000L, reader.GetValue(5));
            Assert.Equal((Byte)200, reader.GetValue(6));
            Assert.Equal((UInt16)60000, reader.GetValue(7));
            Assert.Equal(4000000000U, reader.GetValue(8));
            Assert.Equal((UInt64)9223372036854775807, reader.GetValue(9));
            Assert.Equal(1.5f, reader.GetFloat(10), 5);
            Assert.Equal(3.141592653589793, reader.GetDouble(11), 12);
            Assert.Equal(12345.6789m, reader.GetDecimal(12));
            Assert.Equal("hello", reader.GetString(13));
            Assert.Equal("中文测试", reader.GetString(14));
            Assert.False(await reader.ReadAsync());
        }
        finally
        {
            await DropDatabase(scheme, db);
        }
    }
    #endregion

    #region 参数与空值
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Parameters_And_Null(String scheme)
    {
        if (!Enabled) return;

        var db = NewDatabase();
        try
        {
            await Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t_param (ts TIMESTAMP, name NCHAR(64), score INT)";
            await command.ExecuteNonQueryAsync();

            command.CommandText = "INSERT INTO t_param VALUES (@ts, @name, @score)";
            AddParameter(command, "@ts", new DateTime(2026, 11, 20, 8, 0, 0, 5));
            AddParameter(command, "@name", "O'Reilly\n\"quoted\"");
            AddParameter(command, "@score", DBNull.Value);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            command.Parameters.Clear();
            command.CommandText = "SELECT name, score FROM t_param";
            using var reader = await command.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("O'Reilly\n\"quoted\"", reader.GetString(0));
            Assert.True(reader.IsDBNull(1));
        }
        finally
        {
            await DropDatabase(scheme, db);
        }
    }

    private static void AddParameter(System.Data.Common.DbCommand command, String name, Object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
    #endregion

    #region 多块结果
    [Fact]
    public async Task WebSocket_MultiBlockResult()
    {
        if (!Enabled) return;

        var db = NewDatabase();
        try
        {
            await Execute("ws", null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = NewConnection("ws", db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t_big (ts TIMESTAMP, v INT)";
            await command.ExecuteNonQueryAsync();

            const Int32 total = 5000;
            for (var offset = 0; offset < total; offset += 1000)
            {
                var values = new List<String>(1000);
                for (var i = offset; i < offset + 1000; i++)
                {
                    var ts = new DateTime(2026, 11, 20).AddSeconds(i).ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
                    values.Add($"('{ts}', {i})");
                }

                command.CommandText = "INSERT INTO t_big VALUES " + String.Join(" ", values);
                Assert.Equal(1000, await command.ExecuteNonQueryAsync());
            }

            command.CommandText = "SELECT ts, v FROM t_big ORDER BY ts";
            using var reader = await command.ExecuteReaderAsync();
            var rows = 0;
            while (await reader.ReadAsync())
            {
                Assert.Equal(rows, reader.GetInt32(1));
                rows++;
            }
            Assert.Equal(total, rows);

            command.CommandText = "SELECT COUNT(*) FROM t_big";
            Assert.Equal((Int64)total, Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
        }
        finally
        {
            await DropDatabase("ws", db);
        }
    }
    #endregion

    #region 数据库切换与错误
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task ChangeDatabase_SwitchesTarget(String scheme)
    {
        if (!Enabled) return;

        var db1 = NewDatabase();
        var db2 = NewDatabase();
        try
        {
            await Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db1}");
            await Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db2}");

            using var connection = NewConnection(scheme, db1);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE IF NOT EXISTS t_switch (ts TIMESTAMP, v INT)";
            await command.ExecuteNonQueryAsync();

            connection.ChangeDatabase(db2);
            Assert.Equal(db2, connection.Database);
            command.CommandText = "CREATE TABLE IF NOT EXISTS t_switch (ts TIMESTAMP, v INT)";
            await command.ExecuteNonQueryAsync();

            command.CommandText = "INSERT INTO t_switch VALUES ('2026-11-20 01:00:00.000', 7)";
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            connection.ChangeDatabase(db1);
            command.CommandText = "SELECT COUNT(*) FROM t_switch";
            Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));
        }
        finally
        {
            await DropDatabase(scheme, db1);
            await DropDatabase(scheme, db2);
        }
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Errors_AreMappedToException(String scheme)
    {
        if (!Enabled) return;

        using var connection = NewConnection(scheme, null);
        await connection.OpenAsync();
        using var command = connection.CreateCommand();

        command.CommandText = "SELECT * FROM database_that_does_not_exist.t";
        var ex = await Assert.ThrowsAsync<TDengineException>(() => command.ExecuteScalarAsync());
        Assert.NotEqual(0, ex.Code);

        command.CommandText = "THIS IS NOT SQL";
        var syntax = await Assert.ThrowsAsync<TDengineException>(() => command.ExecuteNonQueryAsync());
        Assert.NotEqual(0, syntax.Code);
    }

    [Fact]
    public async Task Authentication_WithWrongPasswordFails()
    {
        if (!Enabled) return;

        using var connection = new TDengineConnection(new TDengineConnectionStringBuilder
        {
            Server = MakeServer("http"),
            Username = "root",
            Password = "wrong_password",
            Timeout = 10,
        }.ConnectionString);

        await Assert.ThrowsAsync<TDengineException>(() => connection.OpenAsync());
    }
    #endregion

    #region 门面与工厂
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task TdClient_Facade(String scheme)
    {
        if (!Enabled) return;

        using var client = new TdClient
        {
            Server = MakeServer(scheme),
            Timeout = 10,
        };

        var result = await client.ConnectAsync();
        Assert.True(result.RowCount > 0);
        var version = result.Rows[0][0] switch
        {
            Byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes),
            var value => value + "",
        };
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", version);

        var scalar = await client.ExecuteAsync("SELECT 42");
        Assert.Equal(42, Convert.ToInt32(scalar.Rows[0][0], CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Factory_CreatesWorkingConnection()
    {
        if (!Enabled) return;

        using var connection = TDengineFactory.Instance.CreateConnection()!;
        connection.ConnectionString = new TDengineConnectionStringBuilder { Server = MakeServer("http"), Timeout = 10 }.ConnectionString;
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT SERVER_VERSION()";
        var version = await command.ExecuteScalarAsync();
        var text = version switch
        {
            Byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes),
            null => String.Empty,
            _ => version + "",
        };
        Assert.Matches(@"^\d+\.\d+\.\d+\.\d+$", text);
    }
    #endregion

    #region 辅助
    private static String NewDatabase() => "nl_test_" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>把 TDENGINE_SERVER 的 scheme 替换为指定传输方式，端口保持不变</summary>
    private static String MakeServer(String scheme)
    {
        var uri = new Uri(Server!);
        var builder = new UriBuilder(uri)
        {
            Scheme = scheme,
            Path = String.Empty,
            Query = String.Empty,
            Fragment = String.Empty,
        };
        return builder.Uri.ToString().TrimEnd('/');
    }

    private static TDengineConnection NewConnection(String scheme, String? database) => new(new TDengineConnectionStringBuilder
    {
        Server = MakeServer(scheme),
        Database = database ?? String.Empty,
        Username = "root",
        Password = "taosdata",
        Timeout = 10,
        CommandTimeout = 30,
    }.ConnectionString);

    private static async Task Execute(String scheme, String? database, String sql)
    {
        using var connection = NewConnection(scheme, database);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task DropDatabase(String scheme, String database)
    {
        try
        {
            await Execute(scheme, null, $"DROP DATABASE IF EXISTS {database}");
        }
        catch
        {
            // 清理失败不影响测试结论
        }
    }
    #endregion
}
