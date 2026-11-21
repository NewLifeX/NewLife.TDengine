using NewLife.TDengine;
using System.Net;
using System.Text;
using NewLife.Serialization;
using NewLife.TDengine.Rest;

namespace UnitTest;

/// <summary>REST 响应解析测试</summary>
public class RestSessionTests
{
    [Fact]
    public void ParseQuery()
    {
        var json = "{\"code\":0,\"column_meta\":[[\"ts\",\"TIMESTAMP\",8],[\"v\",\"INT\",4],[\"name\",\"NCHAR\",32]],\"data\":[[\"2022-06-29T05:50:55.401Z\",42,\"abc\"]],\"rows\":1}";

        var result = RestSession.ParseResponse(json);

        Assert.Equal(3, result.Columns.Length);
        Assert.Equal(TdDataType.Timestamp, result.Columns[0].DataType);
        Assert.Equal(TdDataType.Int, result.Columns[1].DataType);
        Assert.Equal(TdDataType.NChar, result.Columns[2].DataType);
        Assert.Single(result.Rows);
        var timestamp = (DateTime)result.Rows[0][0]!;
        Assert.Equal(DateTimeKind.Local, timestamp.Kind);
        Assert.Equal(TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2022, 6, 29, 5, 50, 55, 401, DateTimeKind.Utc), TimeZoneInfo.Local), timestamp);
        Assert.Equal(42, result.Rows[0][1]);
        Assert.Equal("abc", result.Rows[0][2]);
    }

    [Fact]
    public void ParseError()
    {
        var ex = Assert.Throws<TDengineException>(() => RestSession.ParseResponse("{\"code\":9728,\"desc\":\"syntax error\"}"));
        Assert.Equal(9728, ex.Code);
        Assert.Contains("syntax error", ex.Message);
    }

    [Fact]
    public void ParseAffected()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[[\"affected_rows\",\"INT\",4]],\"data\":[[7]],\"rows\":1}");
        Assert.True(result.IsUpdate);
        Assert.Equal(7, result.AffectedRows);
        Assert.Equal(1, result.RowCount);
    }

    [Fact]
    public void ParseVarBinary()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[[\"b\",\"VARBINARY\",8]],\"data\":[[\"7f8290\"]],\"rows\":1}");
        var bytes = Assert.IsType<Byte[]>(result.Rows[0][0]);
        Assert.Equal(new Byte[] { 0x7f, 0x82, 0x90 }, bytes);
    }

    [Fact]
    public void ParseDecimal()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[[\"d\",\"DECIMAL(8, 4)\",8]],\"data\":[[1.2345]],\"rows\":1}");
        Assert.Equal(TdDataType.Decimal, result.Columns[0].DataType);
        Assert.Equal(8, result.Columns[0].Precision);
        Assert.Equal(4, result.Columns[0].Scale);
        Assert.Equal(1.2345m, result.Rows[0][0]);
    }



    [Fact]
    public async Task RestEndToEnd()
    {
        var port = GetFreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        var sqls = new List<String>();
        Exception? serverError = null;
        var server = Task.Run(async () =>
        {
            try
            {
                for (var i = 0; i < 2; i++)
                {
                    var context = await listener.GetContextAsync();
                    Assert.Equal("POST", context.Request.HttpMethod);
                    Assert.Equal("/rest/sql/test", context.Request.Url!.AbsolutePath);
                    Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("root:taosdata")), context.Request.Headers["Authorization"]);

                    using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
                    sqls.Add(await reader.ReadToEndAsync());

                    var body = "{\"code\":0,\"column_meta\":[[\"server_version\",\"NCHAR\",32]],\"data\":[[\"3.0.0.0\"]],\"rows\":1}";
                    var bytes = Encoding.UTF8.GetBytes(body);
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    context.Response.Close();
                }
            }
            catch (Exception ex)
            {
                serverError = ex;
            }
        });

        try
        {
            var builder = new TDengineConnectionStringBuilder($"http://127.0.0.1:{port}") { Database = "test" };
            using var session = new RestSession(builder);
            await session.OpenAsync();

            var result = await session.ExecuteAsync("SELECT SERVER_VERSION()");
            Assert.Equal("3.0.0.0", result.Rows[0][0]);

            await server.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Null(serverError);
            Assert.Equal(2, sqls.Count);
            Assert.Equal("SELECT SERVER_VERSION()", sqls[0]);
            Assert.Equal("SELECT SERVER_VERSION()", sqls[1]);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static Int32 GetFreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
    [Fact]
    public void JsonDictionaryShape()
    {
        var message = new Dictionary<String, Object?>
        {
            ["action"] = "conn",
            ["args"] = new Dictionary<String, Object?>
            {
                ["req_id"] = 1L,
                ["user"] = "root",
            },
        };

        var json = message.ToJson();
        Assert.Contains("\"action\":\"conn\"", json);
        Assert.Contains("\"req_id\":1", json);
        Assert.Contains("\"user\":\"root\"", json);
    }
    [Fact]
    public void ParseEmpty()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[],\"data\":[],\"rows\":0}");
        Assert.Equal(0, result.FieldCount);
        Assert.Equal(0, result.RowCount);
    }

    [Fact]
    public void ParseUBigIntBeyondInt64()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[[\"u\",\"BIGINT UNSIGNED\",8]],\"data\":[[18446744073709551615]],\"rows\":1}");

        Assert.Equal(UInt64.MaxValue, result.Rows[0][0]);
    }

    [Fact]
    public void ParseFieldOrderIndependent()
    {
        var result = RestSession.ParseResponse("{\"data\":[[\"2022-06-29T05:50:55.401Z\",42]],\"rows\":1,\"code\":0,\"column_meta\":[[\"ts\",\"TIMESTAMP\",8],[\"v\",\"INT\",4]]}");

        Assert.Equal(2, result.Columns.Length);
        Assert.Equal(TdDataType.Timestamp, result.Columns[0].DataType);
        Assert.Equal(42, result.Rows[0][1]);
    }

    [Fact]
    public void ParseNullAndEscapedValues()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[[\"s\",\"NCHAR\",32],[\"b\",\"BINARY\",32],[\"v\",\"INT\",4]],\"data\":[[\"a\\\"b\",null,null],[\"中文\",\"x y\",1]],\"rows\":2}");

        Assert.Equal("a\"b", result.Rows[0][0]);
        Assert.Null(result.Rows[0][1]);
        Assert.Null(result.Rows[0][2]);
        Assert.Equal("中文", result.Rows[1][0]);
        Assert.Equal(new Byte[] { (Byte)'x', (Byte)' ', (Byte)'y' }, result.Rows[1][1]);
        Assert.Equal(1, result.Rows[1][2]);
    }

    [Fact]
    public void ParseUnknownFields()
    {
        var result = RestSession.ParseResponse("{\"timing\":{\"a\":[1,2]},\"code\":0,\"column_meta\":[[\"v\",\"INT\",4]],\"data\":[[7]],\"rows\":1,\"extra\":[{\"x\":\"y\"}]}");

        Assert.Single(result.Columns);
        Assert.Equal(7, result.Rows[0][0]);
    }

    [Fact]
    public void ParseNumericCellTypes()
    {
        var result = RestSession.ParseResponse("{\"code\":0,\"column_meta\":[[\"ti\",\"TINYINT\",1],[\"si\",\"SMALLINT\",2],[\"i\",\"INT\",4],[\"bi\",\"BIGINT\",8],[\"f\",\"FLOAT\",4],[\"d\",\"DOUBLE\",8],[\"ui\",\"INT UNSIGNED\",4]],\"data\":[[1,2,3,4,1.5,2.5,6]],\"rows\":1}");

        Assert.IsType<SByte>(result.Rows[0][0]);
        Assert.IsType<Int16>(result.Rows[0][1]);
        Assert.IsType<Int32>(result.Rows[0][2]);
        Assert.IsType<Int64>(result.Rows[0][3]);
        Assert.IsType<Single>(result.Rows[0][4]);
        Assert.IsType<Double>(result.Rows[0][5]);
        Assert.IsType<UInt32>(result.Rows[0][6]);
    }

    [Fact]
    public void ParseTruncated()
    {
        Assert.Throws<TDengineException>(() => RestSession.ParseResponse("{\"code\":0,\"column_meta\":[["));

        Assert.Throws<TDengineException>(() => RestSession.ParseResponse(""));
    }
}