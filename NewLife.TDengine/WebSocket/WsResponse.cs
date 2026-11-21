using System.Text;

namespace NewLife.TDengine.WebSocket;

/// <summary>WebSocket 协议响应</summary>
/// <remarks>conn/query/fetch 共用同一套字段，按字段名解析；未出现的字段保持默认值。</remarks>
internal sealed class WsResponse
{
    /// <summary>错误码，0 表示成功</summary>
    public Int32 Code { get; set; }

    /// <summary>错误消息</summary>
    public String? Message { get; set; }

    /// <summary>请求编号，用于匹配等待中的请求</summary>
    public UInt64 ReqId { get; set; }

    /// <summary>结果编号</summary>
    public UInt64 Id { get; set; }

    /// <summary>是否写入类语句</summary>
    public Boolean IsUpdate { get; set; }

    /// <summary>影响行数</summary>
    public Int64 AffectedRows { get; set; }

    /// <summary>本次 fetch 是否已取完</summary>
    public Boolean Completed { get; set; }

    /// <summary>本次 fetch 的行数</summary>
    public Int32 Rows { get; set; }

    /// <summary>时间精度。0 毫秒、1 微秒、2 纳秒</summary>
    public Int32 Precision { get; set; }

    /// <summary>服务端版本。仅 conn 响应携带</summary>
    public String? Version { get; set; }

    /// <summary>预编译语句编号。仅 STMT2 响应携带</summary>
    public UInt64 StmtId { get; set; }

    /// <summary>预编译语句是否为写入语句。仅 STMT2 prepare 响应携带</summary>
    public Boolean IsInsert { get; set; }

    /// <summary>列名</summary>
    public List<String?>? Names { get; set; }

    /// <summary>列类型编码</summary>
    public List<Int32>? Types { get; set; }

    /// <summary>列声明长度</summary>
    public List<Int32>? Lengths { get; set; }

    /// <summary>DECIMAL 精度</summary>
    public List<Int32>? Precisions { get; set; }

    /// <summary>DECIMAL 小数位</summary>
    public List<Int32>? Scales { get; set; }

    /// <summary>列数</summary>
    public Int32 FieldsCount => Names?.Count ?? 0;

    /// <summary>解析响应报文</summary>
    /// <param name="json">报文</param>
    /// <returns></returns>
    public static WsResponse Parse(String json) => Parse(Encoding.UTF8.GetBytes(json));

    /// <summary>解析响应报文</summary>
    /// <param name="json">UTF-8 报文</param>
    /// <returns></returns>
    public static WsResponse Parse(Byte[] json)
    {
        if (json == null) throw new ArgumentNullException(nameof(json));
        if (!TryParse(json, 0, json.Length, out var response)) throw new TDengineException("无法解析 WebSocket 响应");

        return response;
    }

    /// <summary>尝试解析响应报文</summary>
    /// <param name="json">UTF-8 缓冲区</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="length">报文长度</param>
    /// <param name="response">解析结果</param>
    /// <returns>报文不是合法对象时返回 <c>false</c></returns>
    public static Boolean TryParse(Byte[] json, Int32 offset, Int32 length, out WsResponse response)
    {
        response = new WsResponse();
        if (json == null || length <= 0) return false;

        var reader = new TdJsonReader(json, offset, length);
        if (!reader.BeginObject()) return false;

        while (reader.TryReadProperty())
        {
            if (reader.PropertyNameEquals("code"u8))
            {
                if (reader.ReadInt32(out var code)) response.Code = code;
            }
            else if (reader.PropertyNameEquals("message"u8))
            {
                if (reader.ReadString(out var message)) response.Message = message;
            }
            else if (reader.PropertyNameEquals("req_id"u8))
            {
                if (reader.ReadUInt64(out var reqId)) response.ReqId = reqId;
            }
            else if (reader.PropertyNameEquals("id"u8))
            {
                if (reader.ReadUInt64(out var id)) response.Id = id;
            }
            else if (reader.PropertyNameEquals("is_update"u8))
            {
                if (reader.ReadBoolean(out var isUpdate)) response.IsUpdate = isUpdate;
            }
            else if (reader.PropertyNameEquals("affected_rows"u8))
            {
                if (reader.ReadInt64(out var affected)) response.AffectedRows = affected;
            }
            else if (reader.PropertyNameEquals("affected"u8))
            {
                // STMT2 exec 响应用 affected 字段
                if (reader.ReadInt64(out var affected)) response.AffectedRows = affected;
            }
            else if (reader.PropertyNameEquals("completed"u8))
            {
                if (reader.ReadBoolean(out var completed)) response.Completed = completed;
            }
            else if (reader.PropertyNameEquals("rows"u8))
            {
                if (reader.ReadInt32(out var rows)) response.Rows = rows;
            }
            else if (reader.PropertyNameEquals("precision"u8))
            {
                if (reader.ReadInt32(out var precision)) response.Precision = precision;
            }
            else if (reader.PropertyNameEquals("version"u8))
            {
                if (reader.ReadString(out var version)) response.Version = version;
            }
            else if (reader.PropertyNameEquals("stmt_id"u8))
            {
                if (reader.ReadUInt64(out var stmtId)) response.StmtId = stmtId;
            }
            else if (reader.PropertyNameEquals("is_insert"u8))
            {
                if (reader.ReadBoolean(out var isInsert)) response.IsInsert = isInsert;
            }
            else if (reader.PropertyNameEquals("fields"u8))
            {
                // STMT2 prepare：fields 为对象数组，每个元素含 name/field_type/bytes/precision/scale
                if (reader.TryReadValueRange(out var start, out var end, out _))
                    ParseFields(json, offset + start, end - start, response);
            }
            else if (reader.PropertyNameEquals("fields_names"u8))
            {
                response.Names ??= new List<String?>();
                reader.ReadStringList(response.Names);
            }
            else if (reader.PropertyNameEquals("fields_types"u8))
            {
                response.Types ??= new List<Int32>();
                reader.ReadInt32List(response.Types);
            }
            else if (reader.PropertyNameEquals("fields_lengths"u8))
            {
                response.Lengths ??= new List<Int32>();
                reader.ReadInt32List(response.Lengths);
            }
            else if (reader.PropertyNameEquals("fields_precisions"u8))
            {
                response.Precisions ??= new List<Int32>();
                reader.ReadInt32List(response.Precisions);
            }
            else if (reader.PropertyNameEquals("fields_scales"u8))
            {
                response.Scales ??= new List<Int32>();
                reader.ReadInt32List(response.Scales);
            }
            else reader.SkipValue();
        }

        return reader.IsClosed;
    }

    /// <summary>解析 STMT2 的 fields 对象数组</summary>
    private static void ParseFields(Byte[] json, Int32 start, Int32 length, WsResponse response)
    {
        response.Names ??= new List<String?>();
        response.Types ??= new List<Int32>();
        response.Lengths ??= new List<Int32>();
        response.Precisions ??= new List<Int32>();
        response.Scales ??= new List<Int32>();

        var reader = new TdJsonReader(json, start, length);
        if (!reader.BeginArray()) return;

        while (reader.TryReadNextArrayItem())
        {
            String? name = null;
            var type = 0;
            var bytes = 0;
            var precision = 0;
            var scale = 0;

            if (reader.BeginObject())
            {
                while (reader.TryReadProperty())
                {
                    if (reader.PropertyNameEquals("name"u8))
                    {
                        if (reader.ReadString(out var text)) name = text;
                    }
                    else if (reader.PropertyNameEquals("field_type"u8))
                    {
                        if (reader.ReadInt32(out var number)) type = number;
                    }
                    else if (reader.PropertyNameEquals("bytes"u8))
                    {
                        if (reader.ReadInt32(out var number)) bytes = number;
                    }
                    else if (reader.PropertyNameEquals("precision"u8))
                    {
                        if (reader.ReadInt32(out var number)) precision = number;
                    }
                    else if (reader.PropertyNameEquals("scale"u8))
                    {
                        if (reader.ReadInt32(out var number)) scale = number;
                    }
                    else reader.SkipValue();
                }
            }

            response.Names.Add(name);
            response.Types.Add(type);
            response.Lengths.Add(bytes);
            response.Precisions.Add(precision);
            response.Scales.Add(scale);
        }
    }
}
