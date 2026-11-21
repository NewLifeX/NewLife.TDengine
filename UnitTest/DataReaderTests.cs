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
    public void ReadTypedValuesAllTypes()
    {
        var columns = new[]
        {
            TdColumn.Create("b", TdDataType.Bool, 1),
            TdColumn.Create("ti", TdDataType.TinyInt, 1),
            TdColumn.Create("si", TdDataType.SmallInt, 2),
            TdColumn.Create("i", TdDataType.Int, 4),
            TdColumn.Create("bi", TdDataType.BigInt, 8),
            TdColumn.Create("f", TdDataType.Float, 4),
            TdColumn.Create("d", TdDataType.Double, 8),
            TdColumn.Create("bin", TdDataType.Binary, 16),
            TdColumn.Create("ts", TdDataType.Timestamp, 8),
            TdColumn.Create("s", TdDataType.NChar, 16),
            TdColumn.Create("uti", TdDataType.UTinyInt, 1),
            TdColumn.Create("usi", TdDataType.USmallInt, 2),
            TdColumn.Create("ui", TdDataType.UInt, 4),
            TdColumn.Create("ubi", TdDataType.UBigInt, 8),
            TdColumn.Create("json", TdDataType.Json, 16),
            TdColumn.Create("vb", TdDataType.VarBinary, 16),
            TdColumn.Create("dec", TdDataType.Decimal, 8),
            TdColumn.Create("blob", TdDataType.Blob, 16),
            TdColumn.Create("geo", TdDataType.Geometry, 16),
        };
        var row = new Object?[]
        {
            true, (SByte)(-1), (Int16)(-2), -3, -4L, 1.5f, 2.5d, new Byte[] { 1, 2 }, new DateTime(2020, 1, 2, 3, 4, 5), "abc",
            (Byte)5, (UInt16)6, 7u, 8ul, new Byte[] { 3 }, new Byte[] { 4 }, 1.23m, new Byte[] { 5 }, new Byte[] { 6 },
        };

        var session = new FakeSession { Result = new TdResult { Columns = columns, Rows = new Object?[][] { row } } };
        using var connection = new TDengineConnection(session);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM t";
        using var reader = command.ExecuteReader();

        Assert.Equal(columns.Length, reader.FieldCount);
        Assert.True(reader.Read());

        Assert.True(reader.GetBoolean(0));
        Assert.Equal((SByte)(-1), Convert.ToSByte(reader.GetValue(1)));
        Assert.Equal((Int16)(-2), reader.GetInt16(2));
        Assert.Equal(-3, reader.GetInt32(3));
        Assert.Equal(-4L, reader.GetInt64(4));
        Assert.Equal(1.5f, reader.GetFloat(5));
        Assert.Equal(2.5d, reader.GetDouble(6));
        Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5), reader.GetDateTime(8));
        Assert.Equal("abc", reader.GetString(9));
        Assert.Equal((Byte)5, reader.GetByte(10));
        Assert.Equal((UInt16)6, Convert.ToUInt16(reader.GetValue(11)));
        Assert.Equal(7u, Convert.ToUInt32(reader.GetValue(12)));
        Assert.Equal(8ul, Convert.ToUInt64(reader.GetValue(13)));
        Assert.Equal(1.23m, reader.GetDecimal(16));

        var bytes = new Byte[2];
        Assert.Equal(2L, reader.GetBytes(7, 0, bytes, 0, 2));
        Assert.Equal(new Byte[] { 1, 2 }, bytes);

        var chars = new Char[3];
        Assert.Equal(3L, reader.GetChars(9, 0, chars, 0, 3));
        Assert.Equal("abc", new String(chars));

        var values = new Object[columns.Length];
        Assert.Equal(columns.Length, reader.GetValues(values));
        Assert.Equal(true, values[0]);

        var schema = reader.GetSchemaTable();
        Assert.NotNull(schema);
        Assert.Equal(columns.Length, schema!.Rows.Count);
        Assert.Equal("bin", schema.Rows[7]["ColumnName"]);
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
        public String ServerVersion => "3.3.6.13";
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