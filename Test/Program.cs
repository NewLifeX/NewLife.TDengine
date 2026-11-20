using NewLife;
using NewLife.Log;
using NewLife.TDengine;
using NewLife.TDengine.Data;

XTrace.UseConsole();

var server = args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("TDENGINE_SERVER");
if (server.IsNullOrWhiteSpace()) server = "http://127.0.0.1:6041";

Console.WriteLine($"Server: {server}");

using var connection = new TDengineConnection
{
    ConnectionString = $"Server={server};Database=test;Username=root;Password=taosdata",
};

connection.Open();
Console.WriteLine($"Connected: {connection.DataSource}, Version: {connection.ServerVersion}, Mode: {connection.Builder.Mode}");

using var command = connection.CreateCommand();
command.CommandText = "SELECT SERVER_VERSION()";

using var reader = command.ExecuteReader();
while (reader.Read())
{
    Console.WriteLine(reader.GetString(0));
}

Console.WriteLine("OK!");