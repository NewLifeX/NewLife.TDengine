using NewLife;
using NewLife.TDengine;
using NewLife.TDengine.Data;

namespace UnitTest;

/// <summary>真实服务端测试辅助。设置 <c>TDENGINE_SERVER</c> 后启用</summary>
internal static class RealServerHelper
{
    public static String? Server => Environment.GetEnvironmentVariable("TDENGINE_SERVER");

    public static Boolean Enabled => !Server.IsNullOrWhiteSpace();

    public static String NewDatabase() => "nl_test_" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>把 TDENGINE_SERVER 的 scheme 替换为指定传输方式，端口保持不变</summary>
    public static String MakeServer(String scheme)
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

    public static TDengineConnection NewConnection(String scheme, String? database) => new(new TDengineConnectionStringBuilder
    {
        Server = MakeServer(scheme),
        Database = database ?? String.Empty,
        Username = "root",
        Password = "taosdata",
        Timeout = 10,
        CommandTimeout = 30,
    }.ConnectionString);

    public static async Task<Int32> Execute(String scheme, String? database, String sql)
    {
        using var connection = NewConnection(scheme, database);
        await connection.OpenAsync();

        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteNonQueryAsync();
    }

    public static async Task DropDatabase(String scheme, String database)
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
}
