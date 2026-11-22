using System.Data;
using System.Data.Common;
using NewLife.TDengine;
using NewLife.TDengine.Data;
using NewLife.TDengine.Protocol;
using NewLife.TDengine.Rest;
using NewLife.TDengine.WebSocket;

namespace UnitTest;

/// <summary>ADO.NET 通过 REST 假服务端的端到端测试</summary>
public class AdoNetTests
{
    private const String VersionJson = "{\"code\":0,\"column_meta\":[[\"server_version\",\"NCHAR\",32]],\"data\":[[\"3.0.0.0\"]],\"rows\":1}";
    private const String RowsJson = "{\"code\":0,\"column_meta\":[[\"id\",\"INT\",4],[\"name\",\"NCHAR\",32]],\"data\":[[1,\"a\"],[2,null]],\"rows\":2}";
    private const String ScalarJson = "{\"code\":0,\"column_meta\":[[\"v\",\"INT\",4]],\"data\":[[42]],\"rows\":1}";
    private const String AffectedJson = "{\"code\":0,\"column_meta\":[[\"affected_rows\",\"INT\",4]],\"data\":[[2]],\"rows\":1}";
    private const String EmptyJson = "{\"code\":0,\"column_meta\":[],\"data\":[],\"rows\":0}";

    [Fact]
    public async Task ConnectionCommandAndReaderEndToEnd()
    {
        using var server = new FakeRestServer((request, _) =>
        {
            if (request.Body.Contains("SERVER_VERSION")) return Task.FromResult((200, VersionJson));
            if (request.Body.Contains("SELECT id")) return Task.FromResult((200, RowsJson));
            if (request.Body.Contains("INSERT")) return Task.FromResult((200, AffectedJson));
            if (request.Body.Contains("SELECT 42")) return Task.FromResult((200, ScalarJson));
            return Task.FromResult((200, EmptyJson));
        });

        using var connection = new TDengineConnection($"Server={server.BaseUrl};Database=test;Timeout=5;CommandTimeout=5");
        await connection.OpenAsync();

        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Equal("3.0.0.0", connection.ServerVersion);
        Assert.Equal("test", connection.Database);
        Assert.Equal(server.BaseUrl, connection.DataSource);
        Assert.Single(server.GetRequests());
        Assert.Equal("/rest/sql/test", server.GetRequests()[0].Path);

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name FROM t";
        command.CommandTimeout = 5;

        using (var reader = await command.ExecuteReaderAsync())
        {
            Assert.True(await reader.ReadAsync());
            Assert.Equal("id", reader.GetName(0));
            Assert.Equal(1, reader.GetInt32(0));
            Assert.Equal("a", reader.GetString(1));
            Assert.Equal("a", reader["name"]);

            Assert.True(await reader.ReadAsync());
            Assert.Equal(2, reader.GetInt32(0));
            Assert.True(reader.IsDBNull(1));
            Assert.False(await reader.ReadAsync());
            Assert.False(reader.NextResult());

            var schema = reader.GetSchemaTable();
            Assert.NotNull(schema);
            Assert.Equal(2, schema!.Rows.Count);
        }

        command.CommandText = "SELECT 42";
        Assert.Equal(42, await command.ExecuteScalarAsync());

        command.CommandText = "INSERT INTO t(name) VALUES(@name)";
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@name";
        parameter.Value = "O'Reilly";
        command.Parameters.Add(parameter);

        Assert.Equal(2, await command.ExecuteNonQueryAsync());
        Assert.Contains(@"'O\'Reilly'", server.GetRequests().Last().Body);

        connection.ChangeDatabase("db2");
        command.Parameters.Clear();
        command.CommandText = "SELECT 42";
        Assert.Equal(42, await command.ExecuteScalarAsync());
        Assert.Equal("/rest/sql/db2", server.GetRequests().Last().Path);

        Assert.Null(server.Error);
    }

    [Fact]
    public async Task BearerTokenAndTimezone()
    {
        using var server = new FakeRestServer((_, _) => Task.FromResult((200, VersionJson)));

        using var connection = new TDengineConnection($"Server={server.BaseUrl};Database=test;Token=abc;Timezone=Asia/Shanghai;Timeout=5");
        await connection.OpenAsync();

        var request = Assert.Single(server.GetRequests());
        Assert.Equal("Bearer abc", request.Authorization);
        Assert.Contains("tz=Asia%2FShanghai", request.Query);
        Assert.Equal("/rest/sql/test", request.Path);
        Assert.Null(server.Error);
    }

    [Fact(DisplayName = "多次打开关闭连接复用底层 TCP 连接")]
    public async Task ReusesSocketAcrossSessions()
    {
        using var server = new FakeRestServer((_, _) => Task.FromResult((200, VersionJson)));

        for (var i = 0; i < 3; i++)
        {
            using var connection = new TDengineConnection($"Server={server.BaseUrl};Timeout=5");
            await connection.OpenAsync();
        }

        var requests = server.GetRequests();
        Assert.Equal(3, requests.Length);
        Assert.Single(requests.Select(e => e.ClientPort).Distinct());
        Assert.Null(server.Error);
    }

    [Fact]
    public async Task AuthFailureClosesConnection()
    {
        using var server = new FakeRestServer((_, _) => Task.FromResult((401, EmptyJson)));

        using var connection = new TDengineConnection($"Server={server.BaseUrl};Timeout=5");
        var ex = await Assert.ThrowsAsync<TDengineException>(() => connection.OpenAsync());

        Assert.Equal(401, ex.Code);
        Assert.Equal(ConnectionState.Closed, connection.State);
    }

    [Fact]
    public async Task CommandTimeoutIsMappedToTDengineException()
    {
        using var server = new FakeRestServer(async (request, token) =>
        {
            if (request.Body.Contains("SERVER_VERSION")) return (200, VersionJson);

            await Task.Delay(TimeSpan.FromSeconds(3), token);
            return (200, RowsJson);
        });

        using var connection = new TDengineConnection($"Server={server.BaseUrl};Timeout=5;CommandTimeout=5");
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM t";
        command.CommandTimeout = 1;

        var ex = await Assert.ThrowsAsync<TDengineException>(() => command.ExecuteScalarAsync());
        Assert.Contains("超时", ex.Message);
    }

    [Fact]
    public async Task UnsupportedCommandTypeIsRejected()
    {
        using var server = new FakeRestServer((_, _) => Task.FromResult((200, EmptyJson)));
        using var connection = new TDengineConnection($"Server={server.BaseUrl};Timeout=5");
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "sp";

        await Assert.ThrowsAsync<NotSupportedException>(() => command.ExecuteNonQueryAsync());
    }

    [Fact]
    public void FactoryAndParameterCollection()
    {
        var factory = TDengineFactory.Instance;
        Assert.IsType<TDengineConnection>(factory.CreateConnection());
        Assert.IsType<TDengineCommand>(factory.CreateCommand());
        Assert.IsType<TDengineParameter>(factory.CreateParameter());
        Assert.IsType<TDengineConnectionStringBuilder>(factory.CreateConnectionStringBuilder());
        using var adapter = Assert.IsType<TDengineDataAdapter>(factory.CreateDataAdapter());

        var collection = new TDengineParameterCollection();
        var first = new TDengineParameter { ParameterName = "@a", Value = 1 };
        var second = new TDengineParameter { ParameterName = "@b", Value = 2 };
        collection.Add(first);
        collection.Add(second);
        Assert.Equal(2, collection.Count);
        Assert.True(collection.Contains(first));
        Assert.True(collection.Contains("@B"));
        Assert.Equal(1, collection.IndexOf("@b"));
        Assert.Same(second, collection["@b"]);

        var target = new Object[2];
        collection.CopyTo(target, 0);
        Assert.Same(first, target[0]);
        Assert.Same(second, target[1]);

        collection.Insert(0, new TDengineParameter { ParameterName = "@c", Value = 3 });
        Assert.Equal(3, collection.Count);
        collection.RemoveAt("@c");
        Assert.Equal(2, collection.Count);

        collection.Remove(first);
        Assert.Equal(1, collection.Count);
        collection.Clear();
        Assert.Equal(0, collection.Count);
    }

    [Fact]
    public async Task TdClientEndToEnd()
    {
        using var server = new FakeRestServer((request, _) =>
        {
            if (request.Body.Contains("SERVER_VERSION")) return Task.FromResult((200, VersionJson));
            return Task.FromResult((200, ScalarJson));
        });

        using var client = new TdClient
        {
            Server = server.BaseUrl,
            Database = "test",
            Timeout = 5,
        };

        var version = await client.ConnectAsync();
        Assert.Equal("3.0.0.0", version.Rows[0][0]);
        Assert.NotNull(client.Session);

        var result = await client.ExecuteAsync("SELECT 42");
        Assert.Equal(42, result.Rows[0][0]);

        await Assert.ThrowsAsync<ArgumentException>(() => client.ExecuteAsync(""));
        Assert.Null(server.Error);
    }

    [Fact]
    public async Task ConnectionLifecycle()
    {
        using var server = new FakeRestServer((_, _) => Task.FromResult((200, VersionJson)));
        using var connection = new TDengineConnection($"Server={server.BaseUrl};Timeout=5");

        Assert.Equal(ConnectionState.Closed, connection.State);
        connection.ChangeDatabase("db1");
        Assert.Equal("db1", connection.Database);

        await connection.OpenAsync();
        await connection.OpenAsync();
        Assert.Equal(ConnectionState.Open, connection.State);
        Assert.Throws<InvalidOperationException>(() => connection.ConnectionString = $"Server={server.BaseUrl}");

        connection.ChangeDatabase("db2");
        Assert.Equal("db2", connection.Database);

        connection.Close();
        Assert.Equal(ConnectionState.Closed, connection.State);
        Assert.Equal("db2", connection.Database);
        connection.Close();

        connection.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => connection.OpenAsync());
    }

    [Fact]
    public void SessionFactoryCreatesModes()
    {
        using var rest = TdSessionFactory.Create(new TDengineConnectionStringBuilder("http://127.0.0.1"));
        Assert.IsType<RestSession>(rest);

        using var ws = TdSessionFactory.Create(new TDengineConnectionStringBuilder("ws://127.0.0.1"));
        Assert.IsType<WsSession>(ws);

        using var rpc = TdSessionFactory.Create(new TDengineConnectionStringBuilder("tcp://127.0.0.1"));
        Assert.IsType<RpcSession>(rpc);

        Assert.Throws<ArgumentNullException>(() => TdSessionFactory.Create(null!));
    }

    [Fact]
    public void ParameterCollectionMutatesAndCopies()
    {
        var collection = new TDengineParameterCollection();
        var first = new TDengineParameter { ParameterName = "@a", Value = 1 };
        var second = new TDengineParameter { ParameterName = "@b", Value = 2 };
        collection.AddRange(new[] { first, second });

        Assert.Equal(2, collection.Count);
        var items = new List<TDengineParameter>();
        foreach (TDengineParameter item in collection) items.Add(item);
        Assert.Equal(new[] { first, second }, items);

        var replacement = new TDengineParameter { ParameterName = "@a", Value = 3 };
        collection[0] = replacement;
        Assert.Same(replacement, collection[0]);
        Assert.Same(replacement, collection["@a"]);
        Assert.Equal(0, collection.IndexOf("@A"));

        collection.RemoveAt(0);
        Assert.Equal(1, collection.Count);
    }

    [Fact]
    public void DataAdapterOwnsSelectCommandOnlyWhenDefault()
    {
        using var command = new TDengineCommand { CommandText = "SELECT 1" };
        using var adapter = new TDengineDataAdapter(command);
        Assert.Same(command, adapter.SelectCommand);
        adapter.Dispose();
        Assert.Equal("SELECT 1", command.CommandText);
    }

    [Fact]
    public void TransactionPlaceholderRejectsCommitAndRollback()
    {
        using var connection = new TDengineConnection();
        using var transaction = new TDengineTransaction(connection);

        Assert.Same(connection, transaction.Connection);
        Assert.Equal(IsolationLevel.Unspecified, transaction.IsolationLevel);
        Assert.Throws<NotSupportedException>(() => transaction.Commit());
        Assert.Throws<NotSupportedException>(() => transaction.Rollback());
    }

    [Fact]
    public void DataAdapterEventsRejectUseAfterDispose()
    {
        var adapter = new TDengineDataAdapter();
        EventHandler<RowUpdatingEventArgs> updating = (_, _) => { };
        EventHandler<RowUpdatedEventArgs> updated = (_, _) => { };

        adapter.RowUpdating += updating;
        adapter.RowUpdating -= updating;
        adapter.RowUpdated += updated;
        adapter.RowUpdated -= updated;

        adapter.Dispose();

        Assert.Throws<ObjectDisposedException>(() => adapter.RowUpdating += updating);
        Assert.Throws<ObjectDisposedException>(() => adapter.RowUpdated += updated);
    }
}
