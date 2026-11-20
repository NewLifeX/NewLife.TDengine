using NewLife.TDengine.Rest;
using NewLife.TDengine.WebSocket;

namespace NewLife.TDengine;

/// <summary>TDengine 会话工厂</summary>
public static class TdSessionFactory
{
    /// <summary>根据连接字符串创建会话</summary>
    /// <param name="builder">连接字符串构造器</param>
    /// <returns></returns>
    public static ITdSession Create(TDengineConnectionStringBuilder builder)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));

        return builder.Mode switch
        {
            TdConnectionMode.Rest => new RestSession(builder),
            TdConnectionMode.WebSocket => new WsSession(builder),
            TdConnectionMode.Rpc => new Protocol.RpcSession(builder),
            _ => throw new TDengineException($"不支持的连接模式：{builder.Mode}"),
        };
    }
}
