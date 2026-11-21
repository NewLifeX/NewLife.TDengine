using System.Collections;
using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;

namespace NewLife.TDengine.Data;

/// <summary>数据读取器</summary>
internal sealed class TDengineDataReader : DbDataReader
{
    private readonly TDengineCommand _command;
    private readonly CommandBehavior _behavior;
    private readonly TdResult _result;
    private readonly ITdRowSource _source;
    private Int32 _rowIndex = -1;
    private Boolean _closed;

    /// <summary>深度</summary>
    public override Int32 Depth => 0;

    /// <summary>字段数</summary>
    public override Int32 FieldCount => _result.FieldCount;

    /// <summary>是否有数据行</summary>
    public override Boolean HasRows => _result.RowCount > 0;

    /// <summary>是否已关闭</summary>
    public override Boolean IsClosed => _closed;

    /// <summary>影响行数。查询返回 -1</summary>
    public override Int32 RecordsAffected => _result.IsUpdate ? (Int32)Math.Min(_result.AffectedRows, Int32.MaxValue) : -1;

    /// <summary>按名称读取</summary>
    /// <param name="name">列名</param>
    /// <returns></returns>
    public override Object this[String name] => GetValue(GetOrdinal(name));

    /// <summary>按序号读取</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Object this[Int32 ordinal] => GetValue(ordinal);

    /// <summary>实例化</summary>
    /// <param name="command">命令</param>
    /// <param name="behavior">命令行为</param>
    /// <param name="result">执行结果</param>
    public TDengineDataReader(TDengineCommand command, CommandBehavior behavior, TdResult result)
    {
        _command = command;
        _behavior = behavior;
        _result = result;
        _source = result.Source ?? new ArrayRowSource(result.Rows);
    }

    /// <summary>读取下一行</summary>
    /// <returns></returns>
    public override Boolean Read()
    {
        if (_closed) throw new InvalidOperationException("读取器已关闭");

        _rowIndex++;
        return _rowIndex < _result.RowCount;
    }

    /// <summary>下一个结果集</summary>
    /// <returns></returns>
    public override Boolean NextResult() => false;

    /// <summary>关闭读取器</summary>
    public override void Close()
    {
        if (_closed) return;

        _closed = true;
        if ((_behavior & CommandBehavior.CloseConnection) == CommandBehavior.CloseConnection) _command.Connection?.Close();
    }

    /// <summary>销毁</summary>
    /// <param name="disposing">是否释放托管资源</param>
    protected override void Dispose(Boolean disposing)
    {
        if (disposing) Close();

        base.Dispose(disposing);
    }

    /// <summary>获取字段名</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override String GetName(Int32 ordinal) => _result.Columns[ordinal].Name;

    /// <summary>获取字段序号</summary>
    /// <param name="name">列名</param>
    /// <returns></returns>
    public override Int32 GetOrdinal(String name)
    {
        for (var i = 0; i < _result.Columns.Length; i++)
        {
            // EqualIgnoreCase 单参数重载已改为直接比较，不再分配 params 数组
            if (_result.Columns[i].Name.EqualIgnoreCase(name)) return i;
        }
        throw new IndexOutOfRangeException($"找不到列：{name}");
    }

    /// <summary>获取字段类型名</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override String GetDataTypeName(Int32 ordinal) => _result.Columns[ordinal].TypeName;

    /// <summary>获取字段 CLR 类型</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
#if NET6_0_OR_GREATER
    [return: System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields | System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties)]
#endif
    public override Type GetFieldType(Int32 ordinal) => _result.Columns[ordinal].ClrType;

    /// <summary>获取值</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Object GetValue(Int32 ordinal)
    {
        CheckRow();

        var value = _source.GetValue(_rowIndex, ordinal);
        return value ?? DBNull.Value;
    }

    /// <summary>批量获取值</summary>
    /// <param name="values">目标数组</param>
    /// <returns></returns>
    public override Int32 GetValues(Object[] values)
    {
        if (values == null) throw new ArgumentNullException(nameof(values));

        var count = Math.Min(values.Length, FieldCount);
        if (_source is Rest.RestRowSource rest)
        {
            // REST 走整行解码，避免逐列重新扫描同一行正文
            CheckRow();
            rest.ReadRow(_rowIndex, values, count);
            for (var i = 0; i < count; i++) values[i] ??= DBNull.Value;
            return count;
        }

        for (var i = 0; i < count; i++) values[i] = GetValue(i);
        return count;
    }

    /// <summary>是否空值</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Boolean IsDBNull(Int32 ordinal)
    {
        CheckRow();

        return _source.GetValue(_rowIndex, ordinal) == null;
    }

    /// <summary>获取布尔值</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Boolean GetBoolean(Int32 ordinal)
    {
        CheckRow();
        if (_source is WsRowSource ws && ws.GetBlock(_rowIndex, out var row).TryReadBoolean(row, ordinal, out var value)) return value;

        return Convert.ToBoolean(GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    /// <summary>获取字节</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Byte GetByte(Int32 ordinal) => Convert.ToByte(GetValue(ordinal), CultureInfo.InvariantCulture);

    /// <summary>获取字符</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Char GetChar(Int32 ordinal)
    {
        var text = GetString(ordinal);
        if (text.Length == 0) throw new InvalidCastException("空字符串不能转换为字符");
        return text[0];
    }

    /// <summary>获取时间</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override DateTime GetDateTime(Int32 ordinal)
    {
        CheckRow();
        if (_source is WsRowSource ws && ws.GetBlock(_rowIndex, out var row).TryReadDateTime(row, ordinal, out var value)) return value;

        return Convert.ToDateTime(GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    /// <summary>获取小数</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Decimal GetDecimal(Int32 ordinal)
    {
        var value = GetValue(ordinal);
        if (value is String text) return Decimal.Parse(text, CultureInfo.InvariantCulture);
        return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
    }

    /// <summary>获取双精度</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Double GetDouble(Int32 ordinal)
    {
        CheckRow();
        if (_source is WsRowSource ws && ws.GetBlock(_rowIndex, out var row).TryReadDouble(row, ordinal, out var value)) return value;

        return Convert.ToDouble(GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    /// <summary>获取单精度</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Single GetFloat(Int32 ordinal) => Convert.ToSingle(GetValue(ordinal), CultureInfo.InvariantCulture);

    /// <summary>获取 GUID</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Guid GetGuid(Int32 ordinal) => Guid.Parse(GetString(ordinal));

    /// <summary>获取 16 位整数</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Int16 GetInt16(Int32 ordinal) => Convert.ToInt16(GetValue(ordinal), CultureInfo.InvariantCulture);

    /// <summary>获取 32 位整数</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Int32 GetInt32(Int32 ordinal)
    {
        CheckRow();
        if (_source is WsRowSource ws && ws.GetBlock(_rowIndex, out var row).TryReadInt32(row, ordinal, out var value)) return value;

        return Convert.ToInt32(GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    /// <summary>获取 64 位整数</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override Int64 GetInt64(Int32 ordinal)
    {
        CheckRow();
        if (_source is WsRowSource ws && ws.GetBlock(_rowIndex, out var row).TryReadInt64(row, ordinal, out var value)) return value;

        return Convert.ToInt64(GetValue(ordinal), CultureInfo.InvariantCulture);
    }

    /// <summary>获取字符串</summary>
    /// <param name="ordinal">序号</param>
    /// <returns></returns>
    public override String GetString(Int32 ordinal)
    {
        CheckRow();
        if (_source is WsRowSource ws && ws.GetBlock(_rowIndex, out var row).TryReadString(row, ordinal, out var text)) return text;

        var value = GetValue(ordinal);
        return value switch
        {
            String str => str,
            Byte[] bytes => Encoding.UTF8.GetString(bytes),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? String.Empty,
        };
    }

    /// <summary>读取字节</summary>
    /// <param name="ordinal">序号</param>
    /// <param name="dataOffset">数据偏移</param>
    /// <param name="buffer">目标缓冲区</param>
    /// <param name="bufferOffset">缓冲区偏移</param>
    /// <param name="length">长度</param>
    /// <returns></returns>
    public override Int64 GetBytes(Int32 ordinal, Int64 dataOffset, Byte[]? buffer, Int32 bufferOffset, Int32 length)
    {
        var bytes = GetValue(ordinal) switch
        {
            Byte[] data => data,
            String text => Encoding.UTF8.GetBytes(text),
            DBNull => new Byte[0],
            var value => Encoding.UTF8.GetBytes(value + ""),
        };

        if (buffer == null) return bytes.Length;

        var count = (Int32)Math.Min(Math.Max(0, bytes.Length - dataOffset), Math.Min(length, buffer.Length - bufferOffset));
        if (count > 0) Buffer.BlockCopy(bytes, (Int32)dataOffset, buffer, bufferOffset, count);
        return count;
    }

    /// <summary>读取字符</summary>
    /// <param name="ordinal">序号</param>
    /// <param name="dataOffset">数据偏移</param>
    /// <param name="buffer">目标缓冲区</param>
    /// <param name="bufferOffset">缓冲区偏移</param>
    /// <param name="length">长度</param>
    /// <returns></returns>
    public override Int64 GetChars(Int32 ordinal, Int64 dataOffset, Char[]? buffer, Int32 bufferOffset, Int32 length)
    {
        var chars = GetString(ordinal).ToCharArray();
        if (buffer == null) return chars.Length;

        var count = (Int32)Math.Min(Math.Max(0, chars.Length - dataOffset), Math.Min(length, buffer.Length - bufferOffset));
        if (count > 0) Array.Copy(chars, (Int32)dataOffset, buffer, bufferOffset, count);
        return count;
    }

    /// <summary>获取枚举器</summary>
    /// <returns></returns>
    public override IEnumerator GetEnumerator() => new DbEnumerator(this, closeReader: false);

    /// <summary>获取架构表</summary>
    /// <returns></returns>
    public override DataTable? GetSchemaTable()
    {
        var table = new DataTable("SchemaTable");
        table.Columns.Add(SchemaTableColumn.ColumnName, typeof(String));
        table.Columns.Add(SchemaTableColumn.ColumnOrdinal, typeof(Int32));
        table.Columns.Add(SchemaTableColumn.ColumnSize, typeof(Int32));
        table.Columns.Add(SchemaTableColumn.NumericPrecision, typeof(Int32));
        table.Columns.Add(SchemaTableColumn.NumericScale, typeof(Int32));
        table.Columns.Add(SchemaTableColumn.DataType, typeof(Type));
        table.Columns.Add("DataTypeName", typeof(String));
        table.Columns.Add(SchemaTableColumn.AllowDBNull, typeof(Boolean));
        table.Columns.Add(SchemaTableColumn.IsKey, typeof(Boolean));
        table.Columns.Add(SchemaTableColumn.IsUnique, typeof(Boolean));
        table.Columns.Add("BaseCatalogName", typeof(String));
        table.Columns.Add(SchemaTableColumn.BaseColumnName, typeof(String));
        table.Columns.Add(SchemaTableColumn.BaseTableName, typeof(String));
        table.Columns.Add(SchemaTableColumn.IsAliased, typeof(Boolean));
        table.Columns.Add(SchemaTableColumn.IsExpression, typeof(Boolean));
        table.Columns.Add("IsAutoIncrement", typeof(Boolean));
        table.Columns.Add(SchemaTableColumn.IsLong, typeof(Boolean));
        table.Columns.Add("IsReadOnly", typeof(Boolean));

        for (var i = 0; i < _result.Columns.Length; i++)
        {
            var column = _result.Columns[i];
            var row = table.NewRow();
            row[SchemaTableColumn.ColumnName] = column.Name;
            row[SchemaTableColumn.ColumnOrdinal] = i;
            row[SchemaTableColumn.ColumnSize] = column.Length;
            row[SchemaTableColumn.NumericPrecision] = column.Precision;
            row[SchemaTableColumn.NumericScale] = column.Scale;
            row[SchemaTableColumn.DataType] = column.ClrType;
            row["DataTypeName"] = column.TypeName;
            row[SchemaTableColumn.AllowDBNull] = true;
            row[SchemaTableColumn.IsKey] = i == 0;
            row[SchemaTableColumn.IsUnique] = false;
            row["BaseCatalogName"] = _command.Connection?.Database ?? String.Empty;
            row[SchemaTableColumn.BaseColumnName] = column.Name;
            row[SchemaTableColumn.BaseTableName] = String.Empty;
            row[SchemaTableColumn.IsAliased] = false;
            row[SchemaTableColumn.IsExpression] = false;
            row["IsAutoIncrement"] = false;
            row[SchemaTableColumn.IsLong] = false;
            row["IsReadOnly"] = true;
            table.Rows.Add(row);
        }

        return table;
    }

    private void CheckRow()
    {
        if (_closed) throw new InvalidOperationException("读取器已关闭");
        if (_rowIndex < 0 || _rowIndex >= _result.RowCount) throw new InvalidOperationException("未定位到有效数据行，请先调用 Read");
    }
}