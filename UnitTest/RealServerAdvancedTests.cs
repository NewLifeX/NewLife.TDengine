using System.Data;
using System.Globalization;
using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>真实服务端 DDL/DML/分页/参数/DataAdapter 测试</summary>
/// <remarks>
/// 对齐 XCode 的数据库访问方式：DDL 影响行数为 0、批量插入、同时间戳覆盖（Upsert）、
/// LIMIT 分页、? 参数前缀、SHOW/DESCRIBE 元数据查询、DbDataAdapter.Fill 与 DataTable.Load。
/// 设置 <c>TDENGINE_SERVER</c> 后执行，未设置时跳过。
/// </remarks>
[Trait("Category", "RealServer")]
public class RealServerAdvancedTests
{
    public static TheoryData<String> Transports => new() { "http", "ws" };

    #region DDL 与元数据
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Ddl_And_Schema(String scheme)
    {
        if (!RealServerHelper.Enabled) return;

        var db = RealServerHelper.NewDatabase();
        try
        {
            // 数据库 DDL 的影响行数为 0，XCode 以此判断执行成功
            Assert.Equal(0, await RealServerHelper.Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db} KEEP 365"));

            using var connection = RealServerHelper.NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE STABLE IF NOT EXISTS meters (ts TIMESTAMP, current FLOAT, voltage INT) TAGS (location BINARY(16), groupId INT)";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());

            command.CommandText = "CREATE TABLE IF NOT EXISTS m001 USING meters TAGS('bj', 1)";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());

            command.CommandText = "CREATE TABLE IF NOT EXISTS t (ts TIMESTAMP, v INT, name NCHAR(32))";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());

            // SHOW TABLES
            command.CommandText = "SHOW TABLES";
            using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.Equal("table_name", reader.GetName(0));

                var names = new List<String>();
                while (await reader.ReadAsync()) names.Add(reader.GetString(0));

                Assert.Contains("t", names);
                Assert.Contains("m001", names);
            }

            // DESCRIBE
            command.CommandText = "DESCRIBE t";
            using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.True(reader.FieldCount >= 4);
                Assert.Equal("field", reader.GetName(0), ignoreCase: true);

                var fields = new List<String>();
                while (await reader.ReadAsync()) fields.Add(reader.GetString(0));

                Assert.Equal(new[] { "ts", "v", "name" }, fields);
            }

            // 标签列在 DESCRIBE 的 note 中标记为 TAG
            command.CommandText = "DESCRIBE m001";
            using (var reader = await command.ExecuteReaderAsync())
            {
                var tags = new List<String>();
                while (await reader.ReadAsync())
                {
                    if (reader.GetString(3).EqualIgnoreCase("TAG")) tags.Add(reader.GetString(0));
                }

                Assert.Equal(new[] { "location", "groupid" }, tags.Select(e => e.ToLowerInvariant()));
            }

            // 列变更
            command.CommandText = "ALTER TABLE t ADD COLUMN extra INT";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());
            Assert.True(await HasField(command, "t", "extra"));

            command.CommandText = "ALTER TABLE t DROP COLUMN extra";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());
            Assert.False(await HasField(command, "t", "extra"));

            // 删除
            command.CommandText = "DROP TABLE m001";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());
            command.CommandText = "DROP STABLE meters";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());
            command.CommandText = "DROP TABLE t";
            Assert.Equal(0, await command.ExecuteNonQueryAsync());
        }
        finally
        {
            await RealServerHelper.DropDatabase(scheme, db);
        }
    }

    private static async Task<Boolean> HasField(System.Data.Common.DbCommand command, String table, String field)
    {
        command.CommandText = $"DESCRIBE {table}";
        using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (reader.GetString(0).EqualIgnoreCase(field)) return true;
        }
        return false;
    }
    #endregion

    #region DML 增删改查
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Crud_UpsertAndDelete(String scheme)
    {
        if (!RealServerHelper.Enabled) return;

        var db = RealServerHelper.NewDatabase();
        try
        {
            await RealServerHelper.Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = RealServerHelper.NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t (ts TIMESTAMP, v INT, name NCHAR(32))";
            await command.ExecuteNonQueryAsync();

            // 插入
            command.CommandText = "INSERT INTO t VALUES ('2026-11-20 10:00:00.000', 1, 'a')";
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            // 同时间戳覆盖（TDengine 没有 UPDATE，XCode 以 Upsert 实现“改”）
            command.CommandText = "INSERT INTO t VALUES ('2026-11-20 10:00:00.000', 2, 'b')";
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            command.CommandText = "SELECT v, name FROM t WHERE ts = '2026-11-20 10:00:00.000'";
            using (var reader = await command.ExecuteReaderAsync())
            {
                Assert.True(await reader.ReadAsync());
                Assert.Equal(2, reader.GetInt32(0));
                Assert.Equal("b", reader.GetString(1));
                Assert.False(await reader.ReadAsync());
            }

            // 多行插入
            command.CommandText = "INSERT INTO t VALUES ('2026-11-20 10:00:01.000', 3, 'c') ('2026-11-20 10:00:02.000', 4, 'd')";
            Assert.Equal(2, await command.ExecuteNonQueryAsync());

            // 删除
            command.CommandText = "DELETE FROM t WHERE ts = '2026-11-20 10:00:02.000'";
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            command.CommandText = "SELECT COUNT(*) FROM t";
            Assert.Equal(2L, Convert.ToInt64(await command.ExecuteScalarAsync(), CultureInfo.InvariantCulture));

            // UPDATE 不受支持，XCode 关闭 Update 能力
            command.CommandText = "UPDATE t SET v = 9 WHERE ts = '2026-11-20 10:00:00.000'";
            await Assert.ThrowsAsync<TDengineException>(() => command.ExecuteNonQueryAsync());
        }
        finally
        {
            await RealServerHelper.DropDatabase(scheme, db);
        }
    }
    #endregion

    #region 分页与参数
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Paging_LimitAndOffset(String scheme)
    {
        if (!RealServerHelper.Enabled) return;

        var db = RealServerHelper.NewDatabase();
        try
        {
            await RealServerHelper.Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = RealServerHelper.NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t (ts TIMESTAMP, v INT)";
            await command.ExecuteNonQueryAsync();

            var values = new List<String>();
            for (var i = 0; i < 10; i++) values.Add($"('2026-11-20 11:00:{i:00}.000', {i})");
            command.CommandText = "INSERT INTO t VALUES " + String.Join(" ", values);
            Assert.Equal(10, await command.ExecuteNonQueryAsync());

            // XCode 的 PageSplitByLimit：limit n / limit start, n / limit n offset m
            Assert.Equal(new[] { 0, 1, 2 }, await ReadInts(command, "SELECT v FROM t ORDER BY v LIMIT 3"));
            Assert.Equal(new[] { 2, 3, 4 }, await ReadInts(command, "SELECT v FROM t ORDER BY v LIMIT 2, 3"));
            Assert.Equal(new[] { 6, 7, 8, 9 }, await ReadInts(command, "SELECT v FROM t ORDER BY v LIMIT 4 OFFSET 6"));
        }
        finally
        {
            await RealServerHelper.DropDatabase(scheme, db);
        }
    }

    private static async Task<Int32[]> ReadInts(System.Data.Common.DbCommand command, String sql)
    {
        command.CommandText = sql;
        using var reader = await command.ExecuteReaderAsync();

        var list = new List<Int32>();
        while (await reader.ReadAsync()) list.Add(reader.GetInt32(0));
        return list.ToArray();
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task Parameters_XCodeStyle(String scheme)
    {
        if (!RealServerHelper.Enabled) return;

        var db = RealServerHelper.NewDatabase();
        try
        {
            await RealServerHelper.Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = RealServerHelper.NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t (ts TIMESTAMP, v INT, name NCHAR(32))";
            await command.ExecuteNonQueryAsync();

            // XCode 的参数前缀为 ?，即 ?name
            command.CommandText = "INSERT INTO t VALUES (?ts, ?v, ?name)";
            AddParameter(command, "?ts", new DateTime(2026, 11, 20, 12, 0, 0, 500));
            AddParameter(command, "?v", 42);
            AddParameter(command, "?name", "中文");
            Assert.Equal(1, await command.ExecuteNonQueryAsync());

            // 无名参数按顺序替换
            command.Parameters.Clear();
            command.CommandText = "SELECT name FROM t WHERE ts >= ? AND v = ?";
            AddParameter(command, String.Empty, new DateTime(2026, 11, 20, 12, 0, 0));
            AddParameter(command, String.Empty, 42);

            Assert.Equal("中文", await command.ExecuteScalarAsync());
        }
        finally
        {
            await RealServerHelper.DropDatabase(scheme, db);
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

    #region Adapter 与 DataTable
    [Theory]
    [MemberData(nameof(Transports))]
    public async Task DataAdapter_Fill(String scheme)
    {
        if (!RealServerHelper.Enabled) return;

        var db = RealServerHelper.NewDatabase();
        try
        {
            await RealServerHelper.Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = RealServerHelper.NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t (ts TIMESTAMP, v INT)";
            await command.ExecuteNonQueryAsync();
            command.CommandText = "INSERT INTO t VALUES ('2026-11-20 13:00:00.000', 1) ('2026-11-20 13:00:01.000', 2)";
            await command.ExecuteNonQueryAsync();

            command.CommandText = "SELECT ts, v FROM t ORDER BY v";
            using var adapter = TDengineFactory.Instance.CreateDataAdapter();
            adapter.SelectCommand = command;

            var ds = new DataSet();
            Assert.Equal(2, adapter.Fill(ds));
            Assert.Single(ds.Tables);
            Assert.Equal(2, ds.Tables[0].Rows.Count);
            Assert.Equal(2, ds.Tables[0].Columns.Count);
            Assert.Equal(2, Convert.ToInt32(ds.Tables[0].Rows[1]["v"], CultureInfo.InvariantCulture));
        }
        finally
        {
            await RealServerHelper.DropDatabase(scheme, db);
        }
    }

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task DataTable_LoadFromSchemaQuery(String scheme)
    {
        if (!RealServerHelper.Enabled) return;

        var db = RealServerHelper.NewDatabase();
        try
        {
            await RealServerHelper.Execute(scheme, null, $"CREATE DATABASE IF NOT EXISTS {db}");

            using var connection = RealServerHelper.NewConnection(scheme, db);
            await connection.OpenAsync();
            using var command = connection.CreateCommand();

            command.CommandText = "CREATE TABLE IF NOT EXISTS t (ts TIMESTAMP, v INT, name NCHAR(32))";
            await command.ExecuteNonQueryAsync();
            command.CommandText = "INSERT INTO t VALUES ('2026-11-20 14:00:00.000', 7, 'abc')";
            await command.ExecuteNonQueryAsync();

            command.CommandText = "SELECT ts, v, name FROM t";
            using var reader = await command.ExecuteReaderAsync();
            var table = new DataTable();
            table.Load(reader);

            Assert.Equal(3, table.Columns.Count);
            Assert.Single(table.Rows);
            Assert.Equal(7, table.Rows[0]["v"]);
            Assert.Equal("abc", table.Rows[0]["name"]);
        }
        finally
        {
            await RealServerHelper.DropDatabase(scheme, db);
        }
    }
    #endregion

    #region 不支持的操作
    [Fact]
    public async Task Transactions_AreNotSupported()
    {
        if (!RealServerHelper.Enabled) return;

        using var connection = RealServerHelper.NewConnection("http", null);
        await connection.OpenAsync();

        Assert.Throws<NotSupportedException>(() => connection.BeginTransaction());
    }
    #endregion
}
