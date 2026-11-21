using System.ComponentModel;
using System.Text;
using NewLife.Serialization;
using NewLife.TDengine;
using NewLife.TDengine.WebSocket;

namespace UnitTest;

/// <summary>轻量 JSON 读写与协议响应解析测试</summary>
public class TdJsonTests
{
    [Theory]
    [DisplayName("字符串转义后能被通用解析器还原")]
    [InlineData("abc")]
    [InlineData("a\"b")]
    [InlineData("a\\b")]
    [InlineData("line1\nline2\ttab")]
    [InlineData("中文与 emoji 😀")]
    [InlineData("\u0001\u001f")]
    public void AppendString_RoundTrip(String value)
    {
        var builder = new StringBuilder();
        TdJson.AppendString(builder, value);

        var json = "{\"v\":" + builder + "}";
        var dic = JsonParser.Decode(json);

        Assert.NotNull(dic);
        Assert.Equal(value, dic!["v"]);
    }

    [Fact]
    [DisplayName("null 写成 JSON null")]
    public void AppendString_Null()
    {
        var builder = new StringBuilder();
        TdJson.AppendString(builder, null);

        Assert.Equal("null", builder.ToString());
    }

    [Fact]
    [DisplayName("读取顶层字段名与数值")]
    public void Reader_Properties()
    {
        var json = """{"code":0,"message":"","action":"fetch","req_id":639308491722191959,"id":1}""";
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes(json));
        Assert.True(reader.BeginObject());

        var found = 0;
        while (reader.TryReadProperty())
        {
            if (reader.PropertyNameEquals("req_id"u8))
            {
                Assert.True(reader.ReadUInt64(out var reqId));
                Assert.Equal(639308491722191959UL, reqId);
                found++;
            }
            else if (reader.PropertyNameEquals("action"u8))
            {
                Assert.True(reader.ReadString(out var action));
                Assert.Equal("fetch", action);
                found++;
            }
            else
            {
                reader.SkipValue();
            }
        }

        Assert.Equal(2, found);
    }

    [Fact]
    [DisplayName("字段名匹配忽略 ASCII 大小写")]
    public void Reader_KeyIgnoreCase()
    {
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes("""{"Req_Id":7}"""));
        Assert.True(reader.BeginObject());
        Assert.True(reader.TryReadProperty());
        Assert.True(reader.PropertyNameEquals("req_id"u8));
        Assert.True(reader.ReadUInt64(out var value));
        Assert.Equal(7UL, value);
    }

    [Fact]
    [DisplayName("未知字段整体跳过，不影响后续字段")]
    public void Reader_SkipUnknownFields()
    {
        var json = """{"nested":{"a":[1,{"b":"x"}]},"rows_list":[{"c":1},{"c":2}],"wanted":42,"tail":"ok"}""";

        var reader = new TdJsonReader(Encoding.UTF8.GetBytes(json));
        Assert.True(reader.BeginObject());

        var found = 0;
        while (reader.TryReadProperty())
        {
            if (reader.PropertyNameEquals("wanted"u8))
            {
                Assert.True(reader.ReadInt32(out var value));
                Assert.Equal(42, value);
                found++;
            }
            else if (reader.PropertyNameEquals("tail"u8))
            {
                Assert.True(reader.ReadString(out var text));
                Assert.Equal("ok", text);
                found++;
            }
            else
            {
                reader.SkipValue();
            }
        }

        Assert.Equal(2, found);
    }

    [Fact]
    [DisplayName("数值数组与字符串数组")]
    public void Reader_Arrays()
    {
        var json = """{"fields_types":[8,4,-1],"fields_names":["a","b",null],"empty":[]}""";
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes(json));
        Assert.True(reader.BeginObject());

        var types = new List<Int32>();
        var names = new List<String?>();
        var empty = new List<Int32>();
        while (reader.TryReadProperty())
        {
            if (reader.PropertyNameEquals("fields_types"u8)) Assert.Equal(3, reader.ReadInt32List(types));
            else if (reader.PropertyNameEquals("fields_names"u8)) Assert.Equal(3, reader.ReadStringList(names));
            else if (reader.PropertyNameEquals("empty"u8)) Assert.Equal(0, reader.ReadInt32List(empty));
            else reader.SkipValue();
        }

        Assert.Equal([8, 4, -1], types);
        Assert.Equal(["a", "b", null], names);
    }

    [Theory]
    [DisplayName("布尔值兼容多种写法")]
    [InlineData("true", true)]
    [InlineData("false", false)]
    [InlineData("\"true\"", true)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void Reader_Boolean(String literal, Boolean expected)
    {
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes("{\"v\":" + literal + "}"));
        Assert.True(reader.BeginObject());
        Assert.True(reader.TryReadProperty());
        Assert.True(reader.ReadBoolean(out var value));
        Assert.Equal(expected, value);
    }

    [Fact]
    [DisplayName("UTF-8 字节级解码中文与 emoji")]
    public void Reader_Utf8()
    {
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes("""{"v":"中文与 emoji 😀"}"""));
        Assert.True(reader.BeginObject());
        Assert.True(reader.TryReadProperty());
        Assert.True(reader.PropertyNameEquals("v"u8));
        Assert.True(reader.ReadString(out var text));
        Assert.Equal("中文与 emoji 😀", text);
    }

    [Theory]
    [DisplayName("转义字符串按 JSON 规则解码")]
    [InlineData("\"a\\\"b\"", "a\"b")]
    [InlineData("\"a\\\\b\"", "a\\b")]
    [InlineData("\"\\u4e2d\\u6587\"", "中文")]
    [InlineData("\"line1\\nline2\\ttab\"", "line1\nline2\ttab")]
    [InlineData("\"\\ud83d\\ude00\"", "😀")]
    public void Reader_EscapedString(String literal, String expected)
    {
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes("{\"v\":" + literal + "}"));
        Assert.True(reader.BeginObject());
        Assert.True(reader.TryReadProperty());
        Assert.True(reader.ReadString(out var text));
        Assert.Equal(expected, text);
    }

    [Fact]
    [DisplayName("无符号整数支持超过 Int64.MaxValue 的值")]
    public void Reader_UInt64Max()
    {
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes("""{"v":18446744073709551615}"""));
        Assert.True(reader.BeginObject());
        Assert.True(reader.TryReadProperty());
        Assert.True(reader.ReadUInt64(out var value));
        Assert.Equal(UInt64.MaxValue, value);
    }

    [Fact]
    [DisplayName("非法报文返回 false 而不抛异常")]
    public void Reader_Invalid()
    {
        var reader = new TdJsonReader(Encoding.UTF8.GetBytes("not json"));
        Assert.False(reader.BeginObject());

        var reader2 = new TdJsonReader(Encoding.UTF8.GetBytes("{\"v\":"));
        Assert.True(reader2.BeginObject());
        Assert.True(reader2.TryReadProperty());
        Assert.False(reader2.ReadString(out _));
    }

    [Fact]
    [DisplayName("查询响应解析出列信息、结果编号与请求编号")]
    public void Response_Query()
    {
        var json = """{"code":0,"message":"","action":"query","req_id":2,"timing":381266,"id":9007199254740993,"is_update":false,"affected_rows":0,"fields_count":2,"fields_names":["ts","v"],"fields_types":[9,4],"fields_lengths":[8,4],"fields_precisions":[0,0],"fields_scales":[0,0],"precision":1}""";

        var response = WsResponse.Parse(json);

        Assert.Equal(0, response.Code);
        Assert.Equal(2UL, response.ReqId);
        Assert.Equal(2, response.FieldsCount);
        Assert.Equal(9007199254740993UL, response.Id);
        Assert.False(response.IsUpdate);
        Assert.Equal(1, response.Precision);
        Assert.Equal(["ts", "v"], response.Names);
        Assert.Equal([9, 4], response.Types);
        Assert.Equal([8, 4], response.Lengths);
    }

    [Fact]
    [DisplayName("错误响应解析出错误码与消息")]
    public void Response_Error()
    {
        var response = WsResponse.Parse("""{"code":65535,"message":"block is nil","action":"fetch_block","req_id":3}""");

        Assert.Equal(65535, response.Code);
        Assert.Equal("block is nil", response.Message);
        Assert.Equal(3UL, response.ReqId);
        Assert.Equal(0, response.FieldsCount);
    }

    [Fact]
    [DisplayName("写入类响应解析出影响行数")]
    public void Response_Update()
    {
        var response = WsResponse.Parse("""{"code":0,"message":"","id":0,"is_update":true,"affected_rows":2,"fields_count":0}""");

        Assert.True(response.IsUpdate);
        Assert.Equal(2, response.AffectedRows);
    }
}