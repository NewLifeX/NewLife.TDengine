#pragma warning disable CS8765
using System.Data;
using System.Data.Common;
using NewLife.TDengine.WebSocket;

namespace NewLife.TDengine.Data;

/// <summary>数据库连接</summary>
/// <remarks>
/// 通过连接字符串中的 URI scheme 自动选择 REST、WebSocket 或原生 RPC 会话。
/// TDengine 不支持多语句事务，<see cref="DbConnection.BeginTransaction()"/> 会抛出 <see cref="NotSupportedException"/>。
/// </remarks>
public partial class TDengineConnection : DbConnection
{
    #region 属性
    private TDengineConnectionStringBuilder _builder = new();
    private ITdSession? _session;
    private ConnectionState _state;
    private String _serverVersion = String.Empty;
    private Boolean _disposed;
    private Int32 _endpointIndex;
    private String? _poolKey;

    /// <summary>连接字符串</summary>
    public override String ConnectionString
    {
        get => _builder.ConnectionString;
        set
        {
            if (_state == ConnectionState.Open) throw new InvalidOperationException("连接已打开，不能修改连接字符串");

            _builder = new TDengineConnectionStringBuilder(value);
        }
    }

    /// <summary>数据库</summary>
    public override String Database => _session?.Database ?? _builder.Database;

    /// <summary>数据源</summary>
    public override String DataSource => _builder.Server;

    /// <summary>服务端版本</summary>
    public override String ServerVersion => _serverVersion;

    /// <summary>状态</summary>
    public override ConnectionState State => _state;

    /// <summary>连接字符串构造器</summary>
    public TDengineConnectionStringBuilder Builder => _builder;

    /// <summary>当前会话</summary>
    internal ITdSession? Session => _session;

    /// <summary>数据提供者工厂</summary>
    protected override DbProviderFactory DbProviderFactory => TDengineFactory.Instance;
    #endregion

    #region 构造
    /// <summary>实例化</summary>
    public TDengineConnection() { }

    /// <summary>用连接字符串实例化</summary>
    /// <param name="connectionString">连接字符串</param>
    public TDengineConnection(String connectionString) => ConnectionString = connectionString;

    /// <summary>用会话实例化。测试专用</summary>
    /// <param name="session">会话</param>
    internal TDengineConnection(ITdSession session)
    {
        _session = session;
        _state = ConnectionState.Open;
    }
    #endregion

    #region 方法
    /// <summary>打开连接</summary>
    public override void Open() => OpenAsync().GetAwaiter().GetResult();

    /// <summary>异步打开连接</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    /// <remarks>配置多个服务端地址时按顺序尝试，第一个成功即作为当前地址</remarks>
    public override async Task OpenAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (_state == ConnectionState.Open) return;

        _state = ConnectionState.Connecting;
        var endpoints = _builder.EndPoints;
        Exception? lastError = null;
        for (var attempt = 0; attempt < endpoints.Length; attempt++)
        {
            var index = endpoints.Length > 1 && _builder.Failover ? (_endpointIndex + attempt) % endpoints.Length : attempt;
            try
            {
                await OpenAtAsync(endpoints[index], cancellationToken).ConfigureAwait(false);
                _endpointIndex = index;
                _state = ConnectionState.Open;
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
                _session.TryDispose();
                _session = null;

                // 只有单地址或不允许故障转移时，不继续尝试其它地址
                if (endpoints.Length == 1 || !_builder.Failover) break;
            }
        }

        _state = ConnectionState.Closed;
        if (lastError != null) throw lastError;
        throw new TDengineException("没有可用的 TDengine 服务端地址");
    }

    private async Task OpenAtAsync(TdEndpoint endpoint, CancellationToken cancellationToken)
    {
        var builder = CloneFor(endpoint);
        var poolKey = builder.Pooling ? builder.ConnectionString : null;

        // 先取池里的空闲会话，省掉 TCP 建连、WebSocket 升级与 conn 握手
        var pooled = poolKey == null ? null : WsSessionPool.Rent(poolKey, _builder.PoolIdleTimeout);
        if (pooled != null)
        {
            _session = pooled;
            _poolKey = poolKey;
            _serverVersion = pooled.ServerVersion;

            return;
        }

        var session = TdSessionFactory.Create(builder);
        await session.OpenAsync(cancellationToken).ConfigureAwait(false);
        _session = session;
        _poolKey = poolKey;

        // /ws 的 conn 响应与 REST 的版本探测已经带回服务端版本，只有拿不到时才补一次查询
        var version = session.ServerVersion;
        if (version.IsNullOrEmpty())
        {
            var result = await session.ExecuteAsync("SELECT SERVER_VERSION()", cancellationToken).ConfigureAwait(false);
            if (result.RowCount > 0 && result.Rows[0].Length > 0) version = ToText(result.Rows[0][0]);
        }
        _serverVersion = version;
    }

    /// <summary>按指定地址克隆连接字符串，供切换地址时创建会话</summary>
    private TDengineConnectionStringBuilder CloneFor(TdEndpoint endpoint)
    {
        var builder = new TDengineConnectionStringBuilder(_builder.ConnectionString)
        {
            Server = endpoint.Server,
            Port = endpoint.Port,
        };

        return builder;
    }

    /// <summary>关闭连接</summary>
    public override void Close()
    {
        if (_session is WsSession ws)
            WsSessionPool.Return(_poolKey ?? String.Empty, ws);
        else
            _session.TryDispose();

        _session = null;
        _poolKey = null;
        _state = ConnectionState.Closed;
    }

    /// <summary>切换数据库</summary>
    /// <param name="databaseName">数据库名</param>
    public override void ChangeDatabase(String databaseName)
    {
        if (databaseName.IsNullOrWhiteSpace()) throw new ArgumentException("数据库名不能为空", nameof(databaseName));

        if (_session != null)
            _session.Database = databaseName;

        _builder.Database = databaseName;
    }

    /// <summary>清空连接池中的所有空闲会话</summary>
    /// <remarks>服务端重启、或需要彻底断开与某个地址的连接时调用；不影响正在使用的连接</remarks>
    public static void ClearPool() => WsSessionPool.Clear();

    /// <summary>开始事务。TDengine 不支持事务</summary>
    /// <param name="isolationLevel">隔离级别</param>
    /// <returns></returns>
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => throw new NotSupportedException("TDengine 不支持事务");

    /// <summary>创建命令</summary>
    /// <returns></returns>
    protected override DbCommand CreateDbCommand() => new TDengineCommand { Connection = this };

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    /// <remarks>
    /// 连接级故障（网络中断、连接关闭、读写超时）时，按 <see cref="TDengineConnectionStringBuilder.AutoReconnect"/> 与
    /// <see cref="TDengineConnectionStringBuilder.Failover"/> 重建连接并重试当前命令，最多重试
    /// <see cref="TDengineConnectionStringBuilder.ReconnectRetries"/> 次。TDengine 写入按时间戳覆盖，重试不会产生重复行。
    /// </remarks>
    internal async Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken)
    {
        var session = _session ?? throw new InvalidOperationException("数据库连接未打开");

        try
        {
            return await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsTransient(ex) && _builder.AutoReconnect && !cancellationToken.IsCancellationRequested)
        {
            var retries = Math.Max(0, _builder.ReconnectRetries);
            if (retries == 0) throw;

            var endpoints = _builder.EndPoints;
            var interval = _builder.ReconnectInterval;
            Exception? lastError = null;
            for (var attempt = 1; attempt <= retries; attempt++)
            {
                if (interval > 0) await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken).ConfigureAwait(false);

                var index = endpoints.Length > 1 && _builder.Failover ? (_endpointIndex + attempt) % endpoints.Length : _endpointIndex;
                try
                {
                    _session.TryDispose();
                    _session = null;

                    await OpenAtAsync(endpoints[index], cancellationToken).ConfigureAwait(false);
                    _endpointIndex = index;

                    return await _session!.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception retryError)
                {
                    lastError = retryError;
                    _session.TryDispose();
                    _session = null;
                    if (!IsTransient(retryError)) break;
                }
            }

            throw lastError ?? ex;
        }
    }

    /// <summary>是否为连接级故障，可自动重连后重试</summary>
    private static Boolean IsTransient(Exception ex)
    {
        if (ex is TDengineException { IsTransient: true }) return true;

        for (var error = ex; error != null; error = error.InnerException)
        {
            if (error is System.Net.Http.HttpRequestException or System.Net.WebSockets.WebSocketException or System.IO.IOException or System.Net.Sockets.SocketException or ObjectDisposedException) return true;
        }

        return false;
    }

    /// <summary>Schemaless 写入（行协议 / Telnet / JSON）</summary>
    /// <param name="data">待写入数据。行协议每行一条记录，例如 <c>weather,city=shanghai temp=21.5 1700000000000</c></param>
    /// <param name="protocol">写入协议，默认行协议</param>
    /// <param name="precision">时间戳精度，默认毫秒</param>
    /// <param name="ttl">数据过期时间（秒），0 表示不过期</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    /// <remarks>
    /// 仅 WebSocket 模式支持：taosAdapter 只在 <c>/ws</c> 上提供 schemaless 入口，REST 模式会抛 <see cref="NotSupportedException"/>。
    /// 写入目标数据库来自连接串的 <c>Database</c>，或 <see cref="ChangeDatabase"/>。
    /// </remarks>
    public async Task WriteSchemalessAsync(String data, TdSchemalessProtocol protocol = TdSchemalessProtocol.Line, TdSchemalessPrecision precision = TdSchemalessPrecision.MilliSecond, Int32 ttl = 0, CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (_session == null) throw new InvalidOperationException("数据库连接未打开");
        if (_session is not NewLife.TDengine.WebSocket.WsSession session)
            throw new NotSupportedException("Schemaless 写入仅支持 WebSocket 连接（taosAdapter 的 REST 接口不提供 schemaless）");

        await session.ExecuteSchemalessAsync(data, protocol, precision, ttl, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>销毁</summary>
    /// <param name="disposing">是否释放托管资源</param>
    protected override void Dispose(Boolean disposing)
    {
        if (disposing) Close();

        _disposed = true;
        base.Dispose(disposing);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(TDengineConnection));
    }

    private static String ToText(Object? value) => value switch
    {
        null => String.Empty,
        Byte[] bytes => System.Text.Encoding.UTF8.GetString(bytes),
        _ => value + "",
    };
    #endregion
}