using System.Data.Common;

namespace NewLife.TDengine;

/// <summary>TDengine 异常</summary>
public class TDengineException : DbException
{
    /// <summary>服务端错误码</summary>
    public Int32 Code { get; }

    /// <summary>服务端错误描述</summary>
    public String? Description { get; }

    /// <summary>实例化</summary>
    /// <param name="message">错误信息</param>
    public TDengineException(String message) : base(message) => Description = message;

    /// <summary>实例化</summary>
    /// <param name="message">错误信息</param>
    /// <param name="innerException">内部异常</param>
    public TDengineException(String message, Exception innerException) : base(message, innerException) => Description = message;

    /// <summary>实例化</summary>
    /// <param name="code">服务端错误码</param>
    /// <param name="message">错误信息</param>
    public TDengineException(Int32 code, String message) : base($"[{code}] {message}")
    {
        Code = code;
        Description = message;
    }
}
