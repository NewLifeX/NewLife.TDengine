using NewLife.Log;

namespace NewLife.TDengine;

/// <summary>TDengine 客户端门面</summary>
/// <remarks>
/// 对 <see cref="Data.TDengineConnection"/> 的轻量封装，适合脚本、工具和简单查询场景。
/// 需要完整 ADO.NET 能力时请直接使用 <see cref="Data.TDengineConnection"/>。
/// </remarks>
public class TdClient : IDisposable
{
    #region 属性
    /// <summary>服务端地址。支持 http://、ws://、tcp:// 前缀</summary>
    public String Server { get; set; } = "tcp://127.0.0.1:6030";

    /// <summary>数据库</summary>
    public String Database { get; set; } = String.Empty;

    /// <summary>用户名</summary>
    public String Username { get; set; } = "root";

    /// <summary>密码</summary>
    public String Password { get; set; } = "taosdata";

    /// <summary>超时。单位秒</summary>
    public Int32 Timeout { get; set; } = 30;

    /// <summary>名称</summary>
    public String? Name { get; set; }

    /// <summary>日志</summary>
    public ILog? Log { get; set; }

    private ITdSession? _session;

    /// <summary>当前会话</summary>
    public ITdSession? Session => _session;
    #endregion

    #region 构造
    /// <summary>销毁</summary>
    public void Dispose()
    {
        _session.TryDispose();
        _session = null;
    }
    #endregion

    #region 方法
    /// <summary>构建连接字符串</summary>
    /// <returns></returns>
    public TDengineConnectionStringBuilder BuildConnectionString() => new()
    {
        Server = Server,
        Database = Database,
        Username = Username,
        Password = Password,
        Timeout = Timeout,
        ApplicationName = Name ?? "NewLife.TDengine",
    };

    /// <summary>打开连接</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<ITdSession> OpenAsync(CancellationToken cancellationToken = default)
    {
        var session = _session;
        if (session != null) return session;

        session = TdSessionFactory.Create(BuildConnectionString());
        await session.OpenAsync(cancellationToken).ConfigureAwait(false);
        _session = session;

        return session;
    }

    /// <summary>连接并返回服务端版本</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<TdResult> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var session = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await session.ExecuteAsync("SELECT SERVER_VERSION()", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public async Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default)
    {
        if (sql.IsNullOrWhiteSpace()) throw new ArgumentException("SQL 语句不能为空", nameof(sql));

        var session = await OpenAsync(cancellationToken).ConfigureAwait(false);
        Log?.Info("[{0}] {1}", Name, sql);

        return await session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
    }
    #endregion
}