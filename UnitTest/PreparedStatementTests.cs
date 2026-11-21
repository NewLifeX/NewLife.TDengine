using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>STMT2 参数绑定：块编码单测 + 真实服务端写入验证</summary>
public class PreparedStatementTests
{
    [Fact]
    [System.ComponentModel.DisplayName("参数块编码：长度在前、列信息含声明长度")]
    public void BlockWriter_FixedColumns()
    {
        var block = TdBlockWriter.Write(
            [TdDataType.Timestamp, TdDataType.Int],
            [8, 4],
            [
                [1700000000000L, 1],
                [1700000001000L, 2],
            ]);

        // STMT2 绑定块：长度在前、版本在后
        Assert.Equal(block.Length, BitConverter.ToInt32(block, 0));
        Assert.Equal(1, BitConverter.ToInt32(block, 4));
        Assert.Equal(2, BitConverter.ToInt32(block, 8));
        Assert.Equal(2, BitConverter.ToInt32(block, 12));

        // 列信息 5 字节：类型 + 声明长度
        Assert.Equal((Byte)TdDataType.Timestamp, block[28]);
        Assert.Equal(8, BitConverter.ToInt32(block, 29));
        Assert.Equal((Byte)TdDataType.Int, block[33]);
        Assert.Equal(4, BitConverter.ToInt32(block, 34));

        // 列数据长度：位图之外的“值区”字节数
        Assert.Equal(2 * 8, BitConverter.ToInt32(block, 38));
        Assert.Equal(2 * 4, BitConverter.ToInt32(block, 42));

        var reader = new NewLife.TDengine.WebSocket.WsBlockReader(block, new[]
        {
            TdColumn.Create("ts", TdDataType.Timestamp, 8),
            TdColumn.Create("v", TdDataType.Int, 4),
        }, 0, TimeZoneInfo.Utc);

        var rows = reader.ReadAll();
        Assert.Equal(2, rows.Length);
        Assert.Equal(1700000001000L, ((DateTime)rows[1][0]! - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds);
        Assert.Equal(2, rows[1][1]);
    }

    [Fact]
    [System.ComponentModel.DisplayName("参数块编码：空值与字符串列")]
    public void BlockWriter_NullAndString()
    {
        var block = TdBlockWriter.Write(
            [TdDataType.Int, TdDataType.NChar],
            [4, 32],
            [
                [1, "abc"],
                [null, null],
            ]);

        var reader = new NewLife.TDengine.WebSocket.WsBlockReader(block, new[]
        {
            TdColumn.Create("v", TdDataType.Int, 4),
            TdColumn.Create("name", TdDataType.NChar, 32),
        }, 0, TimeZoneInfo.Utc);

        var rows = reader.ReadAll();
        Assert.Equal(1, rows[0][0]);
        Assert.Equal("abc", rows[0][1]);
        Assert.Null(rows[1][0]);
        Assert.Null(rows[1][1]);
    }
    [Fact]
    [System.ComponentModel.DisplayName("真实服务端：STMT2 预编译返回参数元数据")]
    public async Task RealServer_Prepare()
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

            command.CommandText = "CREATE TABLE IF NOT EXISTS t_stmt (ts TIMESTAMP, v INT, name NCHAR(32))";
            await command.ExecuteNonQueryAsync();

            using var stmt = await TdPreparedStatement.PrepareAsync(connection, "INSERT INTO t_stmt VALUES (?, ?, ?)");
            Assert.True(stmt.IsInsert);
            Assert.Equal(3, stmt.FieldCount);
            Assert.Equal(["ts", "v", "name"], stmt.FieldNames);
            Assert.Equal([TdDataType.Timestamp, TdDataType.Int, TdDataType.NChar], stmt.FieldTypes);
        }
        finally
        {
            await RealServerHelper.DropDatabase("http", database);
        }
    }

    [Fact]
    [System.ComponentModel.DisplayName("STMT2 绑定写入暂不开放，调用抛出明确异常")]
    public async Task Execute_IsGated()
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
            command.CommandText = "CREATE TABLE IF NOT EXISTS t_stmt (ts TIMESTAMP, v INT, name NCHAR(32))";
            await command.ExecuteNonQueryAsync();

            using var stmt = await TdPreparedStatement.PrepareAsync(connection, "INSERT INTO t_stmt VALUES (?, ?, ?)");
            var error = await Assert.ThrowsAsync<NotSupportedException>(() => stmt.ExecuteAsync([[DateTime.Now, 1, "x"]]));
            Assert.Contains("SEGV", error.Message);
        }
        finally
        {
            await RealServerHelper.DropDatabase("http", database);
        }
    }
}