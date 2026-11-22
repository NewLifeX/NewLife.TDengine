using System.Buffers;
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
    /// <summary>共享 HTTP 处理器。持有套接字池，让多次打开/关闭连接复用同一条 TCP 连接</summary>
    /// <remarks>
    /// ADO.NET 的常规用法是每条命令开关一次连接（XCode 的 <c>DbSession.Process</c> 即如此），
    /// 若每个会话各建一个处理器，则每条 SQL 都要重新握手建连（实测 19.7 → 3.9 毫秒/命令）。
    /// 处理器可并发共享；认证头与超时仍挂在各自的 <see cref="HttpClient"/> 上，互不影响。
    /// </remarks>
    private static readonly HttpClientHandler _sharedHandler = new()
    {
        AllowAutoRedirect = false,
        // REST 是无状态接口；关闭 Cookie 可避免会话之间互相污染，也省掉无用的 Cookie 容器
        UseCookies = false,
    };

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

        _client = new HttpClient(_sharedHandler, disposeHandler: false)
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

        // 请求体编码进池化缓冲：大批量写入时 SQL 文本可达数十 KB，避免每次命令新建一份字节数组
        var byteCount = Encoding.UTF8.GetByteCount(sql);
        var buffer = ArrayPool<Byte>.Shared.Rent(byteCount);
        var written = Encoding.UTF8.GetBytes(sql, 0, sql.Length, buffer, 0);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (_builder.CommandTimeout > 0) cts.CancelAfter(TimeSpan.FromSeconds(_builder.CommandTimeout));

        HttpResponseMessage response;
        Byte[] body;
        try
        {
            using var content = new ByteArrayContent(buffer, 0, written);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/plain") { CharSet = "utf-8" };
            response = await _client.PostAsync(url, content, cts.Token).ConfigureAwait(false);
            body = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TDengineException($"REST 请求超时（{_builder.CommandTimeout} 秒）");
        }
        catch (HttpRequestException ex)
        {
            throw new TDengineException($"无法连接 REST 服务 {url}，请确认 taosAdapter 已启动且端口可达", ex);
        }
        finally
        {
            ArrayPool<Byte>.Shared.Return(buffer);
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

        return RestResponseReader.Parse(Encoding.UTF8.GetBytes(body), statusCode);
    }

    /// <summary>解析 REST 响应</summary>
    /// <param name="body">UTF-8 响应正文</param>
    /// <param name="statusCode">HTTP 状态码</param>
    /// <returns></returns>
    public static TdResult ParseResponse(Byte[] body, Int32 statusCode)
    {
        if (body == null || body.Length == 0) throw new TDengineException($"REST 响应为空（HTTP {statusCode}）");

        return RestResponseReader.Parse(body, statusCode);
    }

    /// <summary>BINARY/VARCHAR 列返回字节数组，按 UTF-8 还原为文本</summary>
    private static String ToText(Object? value) => value switch
    {
        null => String.Empty,
        Byte[] bytes => Encoding.UTF8.GetString(bytes),
        _ => value + "",
    };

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
