namespace NewLife.TDengine;

/// <summary>预编译语句（STMT2 参数绑定）</summary>
/// <remarks>
/// 通过 taosAdapter 的 <c>/ws</c> 二进制协议做参数绑定：值以二进制块下发，不再把值拼进 SQL 文本。
/// 当前支持写入语句（<c>INSERT ... VALUES (?, ?, ...)</c>）；查询语句暂未开放。
/// </remarks>
public sealed class TdPreparedStatement : IDisposable
{
    private readonly WebSocket.WsSession _session;
    private readonly UInt64 _stmtId;
    private Boolean _closed;

    /// <summary>语句编号</summary>
    public UInt64 StatementId => _stmtId;

    /// <summary>参数个数</summary>
    public Int32 FieldCount { get; }

    /// <summary>参数名</summary>
    public String[] FieldNames { get; }

    /// <summary>参数类型</summary>
    public TdDataType[] FieldTypes { get; }

    /// <summary>参数声明长度</summary>
    public Int32[] FieldLengths { get; }

    /// <summary>是否为写入语句</summary>
    public Boolean IsInsert { get; }

    private TdPreparedStatement(WebSocket.WsSession session, UInt64 stmtId, Boolean isInsert, String[] names, TdDataType[] types, Int32[] lengths)
    {
        _session = session;
        _stmtId = stmtId;
        IsInsert = isInsert;
        FieldNames = names;
        FieldTypes = types;
        FieldLengths = lengths;
        FieldCount = types.Length;
    }

    /// <summary>预编译 SQL</summary>
    /// <param name="connection">已打开的连接（仅支持 WebSocket 模式）</param>
    /// <param name="sql">SQL，写入语句用 <c>?</c> 占位</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public static async Task<TdPreparedStatement> PrepareAsync(Data.TDengineConnection connection, String sql, CancellationToken cancellationToken = default)
    {
        if (connection == null) throw new ArgumentNullException(nameof(connection));
        if (sql.IsNullOrWhiteSpace()) throw new ArgumentException("SQL 不能为空", nameof(sql));

        if (connection.Session is not WebSocket.WsSession session)
            throw new NotSupportedException("STMT2 参数绑定仅支持 WebSocket 连接");

        var stmtId = await session.Stmt2InitAsync(cancellationToken).ConfigureAwait(false);
        var response = await session.Stmt2PrepareAsync(stmtId, sql, cancellationToken).ConfigureAwait(false);

        var names = response.Names?.ToArray() ?? [];
        var types = (response.Types ?? []).Select(e => (TdDataType)e).ToArray();
        var lengths = response.Lengths?.ToArray() ?? [];

        return new TdPreparedStatement(session, stmtId, response.IsInsert, names!, types, lengths);
    }

    /// <summary>绑定参数并执行，返回影响行数</summary>
    /// <param name="rows">行数据，每行长度等于参数个数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    /// <remarks>
    /// <para>暂未开放：taosAdapter 3.3.6.13 收到本驱动按协议构造的 STMT2 绑定块后，<c>stmt2_bind</c> 返回成功，
    /// 但随后的 <c>stmt2_exec</c> 会让 taosAdapter 进程 SEGV 崩溃（已在本机复现多次）。</para>
    /// <para>在绑定块格式与服务端 C 层完全对齐前，写入请使用多行 <c>VALUES</c> 或
    /// <see cref="Data.TDengineConnection.WriteSchemalessAsync"/>，避免把服务端打挂。</para>
    /// </remarks>
    public Task<Int64> ExecuteAsync(Object?[][] rows, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("STMT2 绑定写入暂未开放：taosAdapter 3.3.6.13 在 stmt2_exec 上会崩溃（SEGV，已复现）。请改用多行 VALUES 或 Schemaless 写入。");

    /// <summary>关闭语句</summary>
    public void Dispose()
    {
        if (_closed) return;

        _closed = true;
        try
        {
            _session.Stmt2CloseAsync(_stmtId, default).GetAwaiter().GetResult();
        }
        catch
        {
            // 关闭失败不影响上层
        }
    }
}