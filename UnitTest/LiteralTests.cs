using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>SQL 字面量与参数替换测试</summary>
public class LiteralTests
{
    [Fact]
    public void NullAndBoolean()
    {
        Assert.Equal("NULL", TDengineCommand.ToLiteral(null));
        Assert.Equal("NULL", TDengineCommand.ToLiteral(DBNull.Value));
        Assert.Equal("true", TDengineCommand.ToLiteral(true));
        Assert.Equal("false", TDengineCommand.ToLiteral(false));
    }

    [Fact]
    public void StringsAreEscaped()
    {
        Assert.Equal(@"'O\'Reilly'", TDengineCommand.ToLiteral("O'Reilly"));
        Assert.Equal(@"'a\\b'", TDengineCommand.ToLiteral(@"a\b"));
        Assert.Equal(@"'line\nnext'", TDengineCommand.ToLiteral("line\nnext"));
    }

    [Fact]
    public void DatesAndNumbersAreInvariant()
    {
        var time = new DateTime(2026, 11, 20, 12, 34, 56, 789);
        Assert.Equal("'2026-11-20 12:34:56.789'", TDengineCommand.ToLiteral(time));
        Assert.Equal("1.5", TDengineCommand.ToLiteral(1.5f));
        Assert.Equal("2.5", TDengineCommand.ToLiteral(2.5d));
        Assert.Equal("3.5", TDengineCommand.ToLiteral(3.5m));
    }

    [Fact]
    public void BytesAndGuid()
    {
        Assert.Equal(@"'\x0102FF'", TDengineCommand.ToLiteral(new Byte[] { 1, 2, 255 }));
        var guid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        Assert.Equal("'11111111-2222-3333-4444-555555555555'", TDengineCommand.ToLiteral(guid));
    }

    [Fact]
    public void ParameterReplacement()
    {
        using var command = new TDengineCommand();
        command.CommandText = "SELECT * FROM t WHERE name = @name AND id = @id";
        command.Parameters.Add(new TDengineParameter { ParameterName = "@name", Value = "abc" });
        command.Parameters.Add(new TDengineParameter { ParameterName = "@id", Value = 42 });

        var sql = command.PrepareSql();
        Assert.Equal("SELECT * FROM t WHERE name = 'abc' AND id = 42", sql);
    }

    [Fact]
    public void QuestionMarkNamedParameters()
    {
        // XCode 的 TDengine 方言以 ? 作为参数前缀
        using var command = new TDengineCommand();
        command.CommandText = "SELECT * FROM t WHERE ts > ?ts AND speed = ?speed";
        command.Parameters.Add(new TDengineParameter { ParameterName = "?ts", Value = new DateTime(2026, 11, 20, 8, 0, 0) });
        command.Parameters.Add(new TDengineParameter { ParameterName = "?speed", Value = 30 });

        var sql = command.PrepareSql();
        Assert.Equal("SELECT * FROM t WHERE ts > '2026-11-20 08:00:00.000' AND speed = 30", sql);
    }

    [Fact]
    public void PositionalParameters()
    {
        using var command = new TDengineCommand();
        command.CommandText = "INSERT INTO t VALUES (?, ?, ?)";
        command.Parameters.Add(new TDengineParameter { Value = new DateTime(2026, 11, 20, 9, 0, 0) });
        command.Parameters.Add(new TDengineParameter { Value = 12.5f });
        command.Parameters.Add(new TDengineParameter { Value = "中文" });

        var sql = command.PrepareSql();
        Assert.Equal("INSERT INTO t VALUES ('2026-11-20 09:00:00.000', 12.5, '中文')", sql);
    }

    [Fact]
    public void ParametersInsideLiteralsAreIgnored()
    {
        using var command = new TDengineCommand();
        command.CommandText = "SELECT * FROM t WHERE note = 'a?b @name' AND id = ?";
        command.Parameters.Add(new TDengineParameter { ParameterName = "@name", Value = "abc" });
        command.Parameters.Add(new TDengineParameter { Value = 7 });

        var sql = command.PrepareSql();
        Assert.Equal("SELECT * FROM t WHERE note = 'a?b @name' AND id = 7", sql);
    }

    [Fact]
    public void NonTextCommandRejected()
    {
        using var connection = new TDengineConnection(new FakeSession());
        using var command = new TDengineCommand { Connection = connection, CommandType = System.Data.CommandType.StoredProcedure, CommandText = "x" };
        Assert.Throws<NotSupportedException>(() => command.Prepare());
    }

    private sealed class FakeSession : ITdSession
    {
        public TdConnectionMode Mode => TdConnectionMode.Rest;
        public String Server => "fake://";
        public String Database { get; set; } = "test";
        public String ServerVersion => "3.3.6.13";
        public Task OpenAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default) => Task.FromResult(new TdResult());
        public void Close() { }
        public void Dispose() { }
    }
}
