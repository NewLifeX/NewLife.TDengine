using System.Data;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>ADO.NET 读取器与命令测试</summary>
public class DataReaderTests
{
    [Fact]
    public void ReadTypedValues()
    {
        var session = new FakeSession
        {
            Result = new TdResult
            {
                Columns = new[]
                {
                    TdColumn.Create("id", TdDataType.Int, 4),
                    TdColumn.Create("name", TdDataType.NChar, 32),
                },
                Rows = new Object?[][]
                {
                    new Object?[] { 1, "stone" },
                    new Object?[] { 2, null },
                },
            },
        };

        using var connection = new TDengineConnection(session);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name FROM t";

        using var reader = command.ExecuteReader();
        Assert.Equal(2, reader.FieldCount);
        Assert.True(reader.HasRows);
        Assert.Equal("id", reader.GetName(0));
        Assert.Equal(typeof(Int32), reader.GetFieldType(0));

        Assert.True(reader.Read());
        Assert.Equal(1, reader.GetInt32(0));
        Assert.Equal("stone", reader.GetString(1));

        Assert.True(reader.Read());
        Assert.Equal(2, reader.GetInt32(0));
        Assert.True(reader.IsDBNull(1));

        Assert.False(reader.Read());
    }

    [Fact]
    public void ExecuteNonQueryAffectedRows()
    {
        var session = new FakeSession { Result = TdResult.FromAffected(3) };

        using var connection = new TDengineConnection(session);
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO t VALUES(now, 1)";

        Assert.Equal(3, command.ExecuteNonQuery());
    }

    [Fact]
    public void ParameterSubstitution()
    {
        var session = new FakeSession { Result = TdResult.FromAffected(1) };

        using var connection = new TDengineConnection(session);
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO t(name) VALUES(@name)";
        command.Parameters.Add(new TDengineParameter { ParameterName = "@name", Value = "O'Reilly" });

        command.ExecuteNonQuery();

        Assert.Contains(@"'O\'Reilly'", session.LastSql);
    }

    [Fact]
    public void TransactionNotSupported()
    {
        var session = new FakeSession();
        using var connection = new TDengineConnection(session);

        Assert.Throws<NotSupportedException>(() => connection.BeginTransaction());
    }

    private sealed class FakeSession : ITdSession
    {
        public TdConnectionMode Mode => TdConnectionMode.Rest;
        public String Server => "fake://";
        public String Database { get; set; } = "test";
        public TdResult? Result { get; set; }
        public String? LastSql { get; private set; }

        public Task OpenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default)
        {
            LastSql = sql;
            return Task.FromResult(Result ?? new TdResult());
        }

        public void Close() { }
        public void Dispose() { }
    }
}