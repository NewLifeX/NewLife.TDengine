namespace NewLife.TDengine;

/// <summary>TDengine 会话接口</summary>
/// <remarks>
/// 屏蔽 REST、WebSocket 与原生 RPC 三种传输差异，向上提供统一的 SQL 执行能力。
/// </remarks>
public interface ITdSession : IDisposable
{
    /// <summary>连接模式</summary>
    TdConnectionMode Mode { get; }

    /// <summary>服务端地址</summary>
    String Server { get; }

    /// <summary>数据库</summary>
    String Database { get; set; }

    /// <summary>服务端版本。会话打开后可用，取不到时为空串</summary>
    String ServerVersion { get; }

    /// <summary>打开连接</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    Task OpenAsync(CancellationToken cancellationToken = default);

    /// <summary>执行 SQL</summary>
    /// <param name="sql">SQL 语句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    Task<TdResult> ExecuteAsync(String sql, CancellationToken cancellationToken = default);

    /// <summary>关闭连接</summary>
    void Close();
}
