using System.Globalization;
using System.Text;

namespace NewLife.TDengine;

/// <summary>TDengine 协议报文的轻量 JSON 读写</summary>
/// <remarks>
/// 只服务 taosAdapter 的 REST 与 /rest/ws 报文：读取时按已知字段取值、未知字段整体跳过，不构造字典也不装箱中间数值；
/// 写入时按固定结构拼装并转义字符串。
/// 通用 JsonParser 在几百字节的小报文上会产生较多临时对象，万行级 REST 响应更会构造庞大的字典、列表与装箱中间层，
/// 因此这里用 UTF-8 字节级读取器直接物化结果集。
/// </remarks>
internal static class TdJson
{
    /// <summary>把字符串写成 JSON 字符串字面量（含首尾引号）</summary>
    /// <param name="builder">目标缓冲</param>
    /// <param name="value">字符串，<c>null</c> 写成 <c>null</c></param>
    public static void AppendString(StringBuilder builder, String? value)
    {
        if (builder == null) throw new ArgumentNullException(nameof(builder));

        if (value == null)
        {
            builder.Append("null");
            return;
        }

        builder.Append('"');
        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            switch (ch)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default:
                    if (ch < 0x20)
                        builder.Append("\\u").Append(((Int32)ch).ToString("x4", CultureInfo.InvariantCulture));
                    else
                        builder.Append(ch);
                    break;
            }
        }
        builder.Append('"');
    }
}
