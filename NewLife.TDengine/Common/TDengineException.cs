using System.Data.Common;

namespace NewLife.TDengine;

/// <summary>TDengine 异常</summary>
public class TDengineException : DbException
{
    private readonly Boolean _isTransient;

    /// <summary>服务端错误码</summary>
    public Int32 Code { get; }

    /// <summary>服务端错误描述</summary>
    public String? Description { get; }

#if NET6_0_OR_GREATER
    /// <summary>是否为连接级故障。为真时连接层可以自动重连或故障转移后重试</summary>
    public override Boolean IsTransient => _isTransient;
#else
    /// <summary>是否为连接级故障。为真时连接层可以自动重连或故障转移后重试</summary>
    public Boolean IsTransient => _isTransient;
#endif

    /// <summary>实例化</summary>
    /// <param name="message">错误信息</param>
    public TDengineException(String message) : base(message) => Description = message;

    /// <summary>实例化</summary>
    /// <param name="message">错误信息</param>
    /// <param name="innerException">内部异常</param>
    public TDengineException(String message, Exception innerException) : base(message, innerException) => Description = message;

    /// <summary>实例化</summary>
    /// <param name="message">错误信息</param>
    /// <param name="innerException">内部异常</param>
    /// <param name="isTransient">是否为连接级故障</param>
    public TDengineException(String message, Exception innerException, Boolean isTransient) : base(message, innerException)
    {
        Description = message;
        _isTransient = isTransient;
    }

    /// <summary>实例化</summary>
    /// <param name="message">错误信息</param>
    /// <param name="isTransient">是否为连接级故障</param>
    public TDengineException(String message, Boolean isTransient) : base(message)
    {
        Description = message;
        _isTransient = isTransient;
    }

    /// <summary>实例化</summary>
    /// <param name="code">服务端错误码</param>
    /// <param name="message">错误信息</param>
    public TDengineException(Int32 code, String message) : base($"[{code}] {message}")
    {
        Code = code;
        Description = message;
    }
}