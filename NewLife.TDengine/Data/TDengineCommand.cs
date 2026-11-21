#pragma warning disable CS8765
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;

namespace NewLife.TDengine.Data;

/// <summary>命令</summary>
public class TDengineCommand : DbCommand
{
    #region 属性
    private readonly TDengineParameterCollection _parameters = new();
    private CancellationTokenSource? _cts;
    private String _commandText = String.Empty;

    /// <summary>命令类型。仅支持 <see cref="CommandType.Text"/></summary>
    public override CommandType CommandType { get; set; } = CommandType.Text;

    /// <summary>命令文本</summary>
    public override String CommandText
    {
        get => _commandText;
        set => _commandText = value ?? String.Empty;
    }

    /// <summary>命令超时。单位秒</summary>
    public override Int32 CommandTimeout { get; set; } = 30;

    /// <summary>数据库连接</summary>
    public new TDengineConnection? Connection
    {
        get => DbConnection as TDengineConnection;
        set => DbConnection = value;
    }

    /// <summary>数据库连接</summary>
    protected override DbConnection? DbConnection { get; set; }

    /// <summary>数据库事务。TDengine 不支持事务</summary>
    protected override DbTransaction? DbTransaction { get; set; }

    /// <summary>参数集合</summary>
    protected override DbParameterCollection DbParameterCollection => _parameters;

    /// <summary>设计时可见</summary>
    public override Boolean DesignTimeVisible { get; set; } = true;

    /// <summary>更新行来源</summary>
    public override UpdateRowSource UpdatedRowSource { get; set; }
    #endregion

    #region 方法
    /// <summary>创建参数</summary>
    /// <returns></returns>
    protected override DbParameter CreateDbParameter() => new TDengineParameter();

    /// <summary>准备执行命令</summary>
    public override void Prepare()
    {
        if (DbConnection == null) throw new InvalidOperationException("未设置数据库连接");
        if (CommandType != CommandType.Text) throw new NotSupportedException($"TDengine 不支持 {CommandType} 命令");
        if (CommandText.IsNullOrWhiteSpace()) throw new InvalidOperationException("未设置命令文本");
    }

    /// <summary>执行查询</summary>
    /// <param name="behavior">命令行为</param>
    /// <returns></returns>
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior) => ExecuteDbDataReaderAsync(behavior, CancellationToken.None).GetAwaiter().GetResult();

    /// <summary>异步执行查询</summary>
    /// <param name="behavior">命令行为</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    protected override async Task<DbDataReader> ExecuteDbDataReaderAsync(CommandBehavior behavior, CancellationToken cancellationToken)
    {
        Prepare();

        var connection = Connection ?? throw new InvalidOperationException("未设置数据库连接");
        if (connection.State != ConnectionState.Open) await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (CommandTimeout > 0) _cts.CancelAfter(TimeSpan.FromSeconds(CommandTimeout));

        try
        {
            var sql = PrepareSql();
            var result = await connection.ExecuteAsync(sql, _cts.Token).ConfigureAwait(false);
            return new TDengineDataReader(this, behavior, result);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TDengineException($"命令执行超时（{CommandTimeout} 秒）");
        }
        finally
        {
            if (_cts != null) { _cts.Dispose(); _cts = null; }
        }
    }

    /// <summary>执行命令</summary>
    /// <returns></returns>
    public override Int32 ExecuteNonQuery()
    {
        using var reader = ExecuteReader(CommandBehavior.SingleResult);
        var affected = reader.RecordsAffected;

        return affected;
    }

    /// <summary>异步执行命令</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public override async Task<Int32> ExecuteNonQueryAsync(CancellationToken cancellationToken)
    {
        using var reader = await ExecuteDbDataReaderAsync(CommandBehavior.SingleResult, cancellationToken).ConfigureAwait(false);
        return reader.RecordsAffected;
    }

    /// <summary>执行查询并返回首行首列</summary>
    /// <returns></returns>
    public override Object? ExecuteScalar()
    {
        using var reader = ExecuteReader(CommandBehavior.SingleRow | CommandBehavior.SingleResult);
        return reader.Read() && reader.FieldCount > 0 ? reader.GetValue(0) : null;
    }

    /// <summary>异步执行查询并返回首行首列</summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns></returns>
    public override async Task<Object?> ExecuteScalarAsync(CancellationToken cancellationToken)
    {
        using var reader = await ExecuteDbDataReaderAsync(CommandBehavior.SingleRow | CommandBehavior.SingleResult, cancellationToken).ConfigureAwait(false);
        return reader.Read() && reader.FieldCount > 0 ? reader.GetValue(0) : null;
    }

    /// <summary>取消执行</summary>
    public override void Cancel() => _cts?.Cancel();

    /// <summary>参数替换后的 SQL</summary>
    /// <remarks>
    /// 支持 <c>@name</c>、<c>:name</c>、<c>?name</c> 三种命名占位符，以及无名参数的裸 <c>?</c> 占位符（按参数顺序）。
    /// 字符串字面量内不替换，兼容 XCode 等上层框架使用 <c>?</c> 作为参数前缀。
    /// </remarks>
    /// <returns></returns>
    internal String PrepareSql()
    {
        var sql = CommandText;
        if (sql.IsNullOrEmpty() || _parameters.Count == 0) return sql;

        var named = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase);
        var positional = new List<String>();
        foreach (TDengineParameter parameter in _parameters)
        {
            var literal = ToLiteral(parameter.Value);

            var name = (parameter.ParameterName ?? String.Empty).Trim();
            if (name.Length > 0 && (name[0] == '@' || name[0] == ':' || name[0] == '?')) name = name.Substring(1);

            if (name.IsNullOrEmpty())
                positional.Add(literal);
            else
                named[name] = literal;
        }

        var builder = new StringBuilder(sql.Length + 16);
        var index = 0;
        var position = 0;
        while (index < sql.Length)
        {
            var ch = sql[index];

            // 字符串字面量原样保留，避免替换其中的 ?/@name
            if (ch == '\'')
            {
                var end = FindLiteralEnd(sql, index);
                builder.Append(sql, index, end - index);
                index = end;
                continue;
            }

            if ((ch == '@' || ch == ':' || ch == '?') && TryReadName(sql, index + 1, out var nameEnd))
            {
                var name = sql.Substring(index + 1, nameEnd - index - 1);
                if (named.TryGetValue(name, out var literal))
                {
                    builder.Append(literal);
                    index = nameEnd;
                    continue;
                }
            }

            if (ch == '?' && position < positional.Count)
            {
                builder.Append(positional[position++]);
                index++;
                continue;
            }

            builder.Append(ch);
            index++;
        }

        return builder.ToString();
    }

    private static Boolean IsNameChar(Char ch) => ch == '_' || ch == '$' || Char.IsLetterOrDigit(ch);

    private static Boolean TryReadName(String sql, Int32 start, out Int32 end)
    {
        var index = start;
        while (index < sql.Length && IsNameChar(sql[index])) index++;

        end = index;
        return index > start;
    }

    private static Int32 FindLiteralEnd(String sql, Int32 start)
    {
        // 单引号字符串，支持反斜杠转义与 '' 双写
        var index = start + 1;
        while (index < sql.Length)
        {
            var ch = sql[index];
            if (ch == '\\')
            {
                index += 2;
                continue;
            }
            if (ch == '\'')
            {
                if (index + 1 < sql.Length && sql[index + 1] == '\'')
                {
                    index += 2;
                    continue;
                }
                return index + 1;
            }
            index++;
        }
        return sql.Length;
    }

    /// <summary>把参数值转换为 SQL 字面量</summary>
    /// <param name="value">参数值</param>
    /// <returns></returns>
    public static String ToLiteral(Object? value)
    {
        if (value == null || value == DBNull.Value) return "NULL";

        switch (value)
        {
            case String text:
                return "'" + Escape(text) + "'";
            case Char ch:
                return "'" + Escape(ch.ToString()) + "'";
            case Boolean flag:
                return flag ? "true" : "false";
            case DateTime time:
                return "'" + time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "'";
            case DateTimeOffset time:
                return "'" + time.ToString("yyyy-MM-dd HH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + "'";
            case Guid guid:
                return "'" + guid + "'";
            case Byte[] bytes:
                return "'\\x" + bytes.ToHex() + "'";
            case Single single:
                if (Single.IsNaN(single) || Single.IsInfinity(single)) throw new TDengineException("不支持 NaN 或 Infinity 参数");
                return single.ToString("R", CultureInfo.InvariantCulture);
            case Double number:
                if (Double.IsNaN(number) || Double.IsInfinity(number)) throw new TDengineException("不支持 NaN 或 Infinity 参数");
                return number.ToString("R", CultureInfo.InvariantCulture);
            case Decimal decimalValue:
                return decimalValue.ToString(CultureInfo.InvariantCulture);
            case Enum enumValue:
                return Convert.ToInt64(enumValue, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            case IFormattable formattable:
                return formattable.ToString(null, CultureInfo.InvariantCulture) ?? "NULL";
            default:
                return "'" + Escape(value + "") + "'";
        }
    }

    private static String Escape(String? value)
    {
        if (value.IsNullOrEmpty()) return String.Empty;

        var builder = new StringBuilder(value.Length + 8);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\': builder.Append("\\\\"); break;
                case '\'': builder.Append("\\'"); break;
                case '\0': builder.Append("\\0"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                case '\b': builder.Append("\\b"); break;
                default: builder.Append(ch); break;
            }
        }
        return builder.ToString();
    }
    #endregion
}
