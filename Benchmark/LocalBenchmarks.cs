using System.Globalization;
using System.Text;
using BenchmarkDotNet.Attributes;
using NewLife.Serialization;
using NewLife.TDengine;
using NewLife.TDengine.Data;
using NewLife.TDengine.Rest;
using NewLife.TDengine.WebSocket;

namespace Benchmark;

/// <summary>纯客户端开销基准：参数转义、REST JSON 解析、WebSocket 二进制块解析</summary>
[MemoryDiagnoser]
[ShortRunJob]
public class LocalBenchmarks
{
    private TdColumn[] _columns = null!;
    private Byte[] _block = null!;
    private String _json = null!;
    private Byte[] _jsonBytes = null!;
    private Byte[] _smallBytes = null!;

    [GlobalSetup]
    public void Setup()
    {
        _columns =
        [
            TdColumn.Create("ts", TdDataType.Timestamp, 8),
            TdColumn.Create("v", TdDataType.Int, 4),
            TdColumn.Create("s", TdDataType.Binary, 32),
        ];
        _block = BuildBlock(1000);
        _json = BuildRestJson(1000);
        _jsonBytes = Encoding.UTF8.GetBytes(_json);
        _smallBytes = Encoding.UTF8.GetBytes("{\"code\":0,\"column_meta\":[[\"ts\",\"TIMESTAMP\",8],[\"v\",\"INT\",4],[\"name\",\"NCHAR\",32]],\"data\":[[\"2022-06-29T05:50:55.401Z\",42,\"abc\"]],\"rows\":1}");
    }

    [Benchmark(Description = "参数转义为 SQL 字面量")]
    public String ParameterLiteral() => TDengineCommand.ToLiteral("O'Reilly \"quoted\"\n中文");

    [Benchmark(Description = "REST 解析 1000 行 JSON")]
    public TdResult ParseRest() => RestSession.ParseResponse(_jsonBytes, 200);

    [Benchmark(Description = "REST 解析点查响应")]
    public TdResult ParseRestSmall() => RestSession.ParseResponse(_smallBytes, 200);

    [Benchmark(Description = "JsonParser 解码 1000 行 JSON")]
    public IDictionary<String, Object?>? ParseRestJsonParser() => JsonParser.Decode(_json);

    [Benchmark(Description = "WS 解析 1000 行二进制块")]
    public Object?[][] ParseBlock() => new WsBlockReader(_block, _columns, 0).ReadAll();

    [Benchmark(Description = "WS 按需读取 1000 行整数列")]
    public Int32 ReadBlockLazy()
    {
        var reader = new WsBlockReader(_block, _columns, 0);
        var sum = 0;
        for (var row = 0; row < reader.Rows; row++) sum += (Int32)reader.Read(row, 1)!;

        return sum;
    }

    [Benchmark(Description = "WS 按需无装箱读取 1000 行整数列")]
    public Int32 ReadBlockTyped()
    {
        var reader = new WsBlockReader(_block, _columns, 0);
        var sum = 0;
        for (var row = 0; row < reader.Rows; row++)
        {
            if (reader.TryReadInt32(row, 1, out var value)) sum += value;
        }

        return sum;
    }

    [Benchmark(Description = "WS 物化后读取 1000 行整数列")]
    public Int32 ReadBlockMaterialized()
    {
        var rows = new WsBlockReader(_block, _columns, 0).ReadAll();
        var sum = 0;
        for (var row = 0; row < rows.Length; row++) sum += (Int32)rows[row][1]!;

        return sum;
    }

    private static String BuildRestJson(Int32 rows)
    {
        var builder = new StringBuilder(rows * 64);
        builder.Append("{\"code\":0,\"column_meta\":[[\"ts\",\"TIMESTAMP\",8],[\"v\",\"INT\",4],[\"s\",\"BINARY\",32]],\"data\":[");
        for (var i = 0; i < rows; i++)
        {
            if (i > 0) builder.Append(',');
            var ts = new DateTime(2026, 1, 1).AddSeconds(i).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            builder.Append($"[\"{ts}\",{i},\"value-{i}\"]");
        }
        builder.Append("],\"rows\":").Append(rows).Append('}');
        return builder.ToString();
    }

    private static Byte[] BuildBlock(Int32 rows)
    {
        const Int32 cols = 3;
        const Int32 header = 28;
        var bitmapLen = (rows + 7) >> 3;
        var tsSize = rows * 8;
        var vSize = rows * 4;
        var sData = 0L;
        var values = new List<String>(rows);
        for (var i = 0; i < rows; i++)
        {
            values.Add("value-" + i);
            sData += 2 + values[i].Length;
        }

        var dataOffset = header + cols * 5 + cols * 4;
        var total = dataOffset + bitmapLen + tsSize + bitmapLen + vSize + rows * 4 + (Int32)sData;
        var block = new Byte[total];

        void Write(Int32 offset, Int32 value) => BitConverter.GetBytes(value).CopyTo(block, offset);

        Write(0, 1);
        Write(4, total);
        Write(8, rows);
        Write(12, cols);
        Write(16, 0);
        block[28] = (Byte)TdDataType.Timestamp;
        block[33] = (Byte)TdDataType.Int;
        block[38] = (Byte)TdDataType.Binary;
        Write(header + cols * 5, tsSize);
        Write(header + cols * 5 + 4, vSize);
        Write(header + cols * 5 + 8, (Int32)sData);

        var offset = dataOffset;
        // ts：位图 + 8 字节时间戳
        offset += bitmapLen;
        var epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < rows; i++) BitConverter.GetBytes((epoch.AddSeconds(i) - DateTime.UnixEpoch).Ticks / 10000).CopyTo(block, offset + i * 8);
        offset += tsSize;

        // v：位图 + 4 字节整数
        offset += bitmapLen;
        for (var i = 0; i < rows; i++) Write(offset + i * 4, i);
        offset += vSize;

        // s：偏移数组 + 数据区
        var dataStart = offset + rows * 4;
        var position = 0;
        for (var i = 0; i < rows; i++)
        {
            Write(offset + i * 4, position);
            var bytes = Encoding.UTF8.GetBytes(values[i]);
            BitConverter.GetBytes((UInt16)bytes.Length).CopyTo(block, dataStart + position);
            bytes.CopyTo(block, dataStart + position + 2);
            position += 2 + bytes.Length;
        }

        return block;
    }
}
