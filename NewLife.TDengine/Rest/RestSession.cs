using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace NewLife.TDengine.Rest;

/// <summary>HTTP REST 会话</summary>
/// <remarks>
/// 通过 taosAdapter 的 <c>/rest/sql[/db]</c> 接口执行 SQL。REST 是无状态接口，
/// 连接后每条 SQL 单独请求，数据库名通过 URL 路径传递。
/// </remarks>
public sealed class RestSession : ITdSession
{
    private readonly TDengineConnectionStringBuilder _builder;
    private readonly HttpClient _client;
    private readonly Uri _baseUri;
    private String _serverVersion = String.Empty;
    private Boolean _disposed;

    /// <summary>连接模式</summary>
    public TdConnectionMode Mode => TdConnectionMode.Rest;

    /// <summary>服务端地址</summary>
    public String Server { get; }

    /// <summary>数据库</summary>
    public String Database { get; set; }

    /// <summary>服务端版本</summary>
    public String ServerVersion => _serverVersion;

    /// <summary>实例化</summary>
    /// <param name="builder">连接字符串构造器</param>
    public RestSession(TDengineConnectionStringBuilder builder)
    {
        _builder = builder ?? throw new ArgumentNullException(nameof(builder));

        var endpoint = builder.EndPoint;
        Server = endpoint.Server;
        Database = builder.Database;
        _baseUri = endpoint.RestBaseUri;

        var handler = new HttpClientHandler { AllowAutoRedirect = false };
        _client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(builder.Timeout > 0 ? builder.Timeout : 30),
        };

        if (!builder.Token.IsNullOrWhiteSpace())
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", builder.Token);
        else
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{builder.Username}:{builder.Password}")));
    }

    /// <summary>打开连接</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task OpenAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (!_serverVersion.IsNullOrEmpty()) return;

        var result = await ExecuteAsync("SELECT SERVER_VERSION()", cancellationToken).ConfigureAwait(false);
        if (result.RowCount > 0 && result.Rows[0].Length > 0) _serverVersion = ToText(result.Rows[0][0]);
    }

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (sql.IsNullOrWhiteSpace()) throw new ArgumentException("SQL 语句不能为空", nameof(sql));

        var url = BuildUri();
        using var content = new StringContent(sql, Encoding.UTF8, "text/plain");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_builder.CommandTimeout > 0) cts.CancelAfter(TimeSpan.FromSeconds(_builder.CommandTimeout));

        HttpResponseMessage response;
        String? body;
        try
        {
            response = await _client.PostAsync(url, content, cts.Token).ConfigureAwait(false);
            body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TDengineException($"REST 请求超时（{_builder.CommandTimeout} 秒）");
        }
        catch (HttpRequestException ex)
        {
            throw new TDengineException($"无法连接 REST 服务 {url}，请确认 taosAdapter 已启动且端口可达", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new TDengineException(401, "REST 认证失败，请检查用户名、密码或 Token");
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new TDengineException(404, "REST 接口不存在，请确认 taosAdapter 版本与地址是否正确");
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
                throw new TDengineException(503, "taosAdapter 暂不可用（可能内存超限或连接池已满）");

            return ParseResponse(body, (Int32)response.StatusCode);
        }
    }

    private Uri BuildUri()
    {
        var path = "/rest/sql";
        if (!Database.IsNullOrWhiteSpace()) path += "/" + Uri.EscapeDataString(Database);

        var builder = new UriBuilder(new Uri(_baseUri, path));
        if (!_builder.Timezone.IsNullOrWhiteSpace())
        {
            var query = "tz=" + Uri.EscapeDataString(_builder.Timezone);
            builder.Query = query;
        }
        return builder.Uri;
    }

    /// <summary>解析 REST 响应</summary>
    /// <param name="body">响应正文</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <returns></returns>
    public static TdResult ParseResponse(String? body, Int32 statusCode = 200)
    {
        if (body.IsNullOrWhiteSpace()) throw new TDengineException($"REST 响应为空（HTTP {statusCode}）");

        var dic = JsonParser.Decode(body);
        if (dic == null) throw new TDengineException($"无法解析 REST 响应：{body}");

        var code = ToInt32(dic.TryGetValue("code", out var codeObj) ? codeObj : null);
        if (code != 0)
        {
            var desc = dic.TryGetValue("desc", out var descObj) ? descObj + "" : body;
            throw new TDengineException(code, desc);
        }

        var columns = new List<TdColumn>();
        if (dic.TryGetValue("column_meta", out var metaObj) && metaObj is IList<Object> metas)
        {
            foreach (var item in metas)
            {
                if (item is not IList<Object> meta || meta.Count < 2) continue;

                var name = meta[0] + "";
                var typeName = meta[1] + "";
                var length = meta.Count > 2 ? ToInt32(meta[2]) : 0;
                var type = TdDataTypeHelper.Parse(typeName);
                var column = new TdColumn { Name = name, DataType = type, Length = length };
                if (type == TdDataType.Decimal)
                {
                    TdDataTypeHelper.ParseDecimal(typeName, out var precision, out var scale);
                    column.Precision = precision;
                    column.Scale = scale;
                }
                columns.Add(column);
            }
        }

        var rows = new List<Object?[]>();
        if (dic.TryGetValue("data", out var dataObj) && dataObj is IList<Object> data)
        {
            foreach (var item in data)
            {
                if (item is not IList<Object> row) continue;

                var values = new Object?[columns.Count];
                for (var i = 0; i < values.Length && i < row.Count; i++)
                {
                    values[i] = ConvertValue(row[i], columns[i]);
                }
                rows.Add(values);
            }
        }

        var result = new TdResult
        {
            Columns = columns.ToArray(),
            Rows = rows.ToArray(),
        };

        if (dic.TryGetValue("rows", out var rowsObj)) result.AffectedRows = ToInt64(rowsObj);
        if (columns.Count == 1 && columns[0].Name.EqualIgnoreCase("affected_rows"))
        {
            result.IsUpdate = true;
            if (result.Rows.Length > 0 && result.Rows[0].Length > 0) result.AffectedRows = ToInt64(result.Rows[0][0]);
        }

        return result;
    }

    private static Object? ConvertValue(Object? value, TdColumn column)
    {
        if (value == null) return null;

        switch (column.DataType)
        {
            case TdDataType.Timestamp:
                return ToDateTime(value);
            case TdDataType.Bool:
                return value is Boolean b ? b : ToInt32(value) != 0;
            case TdDataType.TinyInt:
                return Convert.ToSByte(value, CultureInfo.InvariantCulture);
            case TdDataType.SmallInt:
                return Convert.ToInt16(value, CultureInfo.InvariantCulture);
            case TdDataType.Int:
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            case TdDataType.BigInt:
                return Convert.ToInt64(value, CultureInfo.InvariantCulture);
            case TdDataType.UTinyInt:
                return Convert.ToByte(value, CultureInfo.InvariantCulture);
            case TdDataType.USmallInt:
                return Convert.ToUInt16(value, CultureInfo.InvariantCulture);
            case TdDataType.UInt:
                return Convert.ToUInt32(value, CultureInfo.InvariantCulture);
            case TdDataType.UBigInt:
                return Convert.ToUInt64(value, CultureInfo.InvariantCulture);
            case TdDataType.Float:
                return Convert.ToSingle(value, CultureInfo.InvariantCulture);
            case TdDataType.Double:
                return Convert.ToDouble(value, CultureInfo.InvariantCulture);
            case TdDataType.Decimal:
            case TdDataType.Decimal64:
                try
                {
                    return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
                }
                catch (OverflowException)
                {
                    return Convert.ToString(value, CultureInfo.InvariantCulture);
                }
            case TdDataType.Binary:
            case TdDataType.Json:
                return value is String str ? Encoding.UTF8.GetBytes(str) : value;
            case TdDataType.VarBinary:
            case TdDataType.Geometry:
            case TdDataType.Blob:
            case TdDataType.MediumBlob:
                return FromHex(value + "");
            case TdDataType.NChar:
                return value + "";
            default:
                return value;
        }
    }

    private static DateTime ToDateTime(Object value)
    {
        if (value is DateTime dt) return ToLocal(dt);
        if (value is DateTimeOffset dto) return TimeZoneInfo.ConvertTime(dto, TimeZoneInfo.Local).DateTime;
        if (value is Int64 or Int32)
        {
            var milliseconds = Convert.ToInt64(value, CultureInfo.InvariantCulture);
            var utc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(milliseconds);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.Local);
        }

        if (DateTime.TryParse(value + "", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var result)) return ToLocal(result);

        return DateTime.MinValue;
    }

    /// <summary>REST 默认返回 UTC 时间（小写 z 结尾），统一转换为本地时间，与 WebSocket 行为一致</summary>
    private static DateTime ToLocal(DateTime time) => time.Kind == DateTimeKind.Utc ? TimeZoneInfo.ConvertTimeFromUtc(time, TimeZoneInfo.Local) : time;

    private static Byte[] FromHex(String? hex)
    {
        if (hex.IsNullOrEmpty()) return [];

        var text = hex.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text.Substring(2);
        if (text.Length % 2 != 0) return [];

        var buffer = new Byte[text.Length / 2];
        for (var i = 0; i < buffer.Length; i++)
        {
            if (!Byte.TryParse(text.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)) return [];
            buffer[i] = value;
        }
        return buffer;
    }

    private static Int32 ToInt32(Object? value)
    {
        if (value == null) return 0;
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    /// <summary>BINARY/VARCHAR 列返回字节数组，按 UTF-8 还原为文本</summary>
    private static String ToText(Object? value) => value switch
    {
        null => String.Empty,
        Byte[] bytes => Encoding.UTF8.GetString(bytes),
        _ => value + "",
    };

    private static Int64 ToInt64(Object? value)
    {
        if (value == null) return 0;
        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(RestSession));
    }

    /// <summary>关闭连接</summary>
    public void Close()
    {
        if (_disposed) return;

        _disposed = true;
        _client.Dispose();
    }

    /// <summary>销毁</summary>
    public void Dispose() => Close();
}
