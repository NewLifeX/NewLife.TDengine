using System.Data;
using System.Data.Common;

namespace NewLife.TDengine.Data;

/// <summary>事务占位</summary>
/// <remarks>TDengine 不支持事务，创建事务时即抛出 <see cref="NotSupportedException"/>。</remarks>
public class TDengineTransaction : DbTransaction
{
    private readonly TDengineConnection _connection;

    internal TDengineTransaction(TDengineConnection connection) => _connection = connection;

    /// <summary>数据库连接</summary>
    protected override DbConnection DbConnection => _connection;

    /// <summary>隔离级别</summary>
    public override IsolationLevel IsolationLevel => IsolationLevel.Unspecified;

    /// <summary>提交事务</summary>
    public override void Commit() => throw new NotSupportedException("TDengine 不支持事务");

    /// <summary>回滚事务</summary>
    public override void Rollback() => throw new NotSupportedException("TDengine 不支持事务");
}