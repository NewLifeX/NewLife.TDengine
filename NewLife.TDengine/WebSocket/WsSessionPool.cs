using System.Collections.Concurrent;

namespace NewLife.TDengine.WebSocket;

/// <summary>WebSocket 会话池</summary>
/// <remarks>
/// ADO.NET 的常规用法是每条命令开关一次连接（XCode 的 <c>DbSession</c> 即如此）。
/// 每次开关都重新握手的话，TCP 建连 + WebSocket 升级 + conn 动作会盖过 SQL 本身的耗时
/// （实测建连后点查 4.50 毫秒，其中约 2.6 毫秒是握手）。这里按连接字符串缓存空闲会话，
/// 关闭时归还、打开时优先取用，把单命令成本压回查询本身。
/// </remarks>
internal static class WsSessionPool
{
    /// <summary>每个连接字符串最多缓存的空闲会话数</summary>
    private const Int32 MaxIdle = 8;

    private static readonly ConcurrentDictionary<String, ConcurrentBag<WsSession>> _idle = new(StringComparer.Ordinal);

    /// <summary>取一个可用会话，没有空闲会话时返回 <see langword="null"/></summary>
    /// <param name="key">连接字符串</param>
    /// <returns></returns>
    public static WsSession? Rent(String key)
    {
        if (key.IsNullOrEmpty() || !_idle.TryGetValue(key, out var bag)) return null;

        while (bag.TryTake(out var session))
        {
            if (session.CanPool) return session;

            session.TryDispose();
        }

        return null;
    }

    /// <summary>归还会话。不可复用或超出上限时直接释放</summary>
    /// <param name="key">连接字符串</param>
    /// <param name="session">会话</param>
    public static void Return(String key, WsSession session)
    {
        if (session == null) return;

        if (key.IsNullOrEmpty() || !session.CanPool)
        {
            session.TryDispose();
            return;
        }

        var bag = _idle.GetOrAdd(key, _ => new ConcurrentBag<WsSession>());
        if (bag.Count >= MaxIdle)
        {
            session.TryDispose();
            return;
        }

        bag.Add(session);
    }

    /// <summary>清空所有空闲会话</summary>
    public static void Clear()
    {
        foreach (var item in _idle)
        {
            while (item.Value.TryTake(out var session)) session.TryDispose();
        }

        _idle.Clear();
    }
}
