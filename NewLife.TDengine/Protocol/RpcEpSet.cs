namespace NewLife.TDengine.Protocol;

/// <summary>RPC 端点集合</summary>
/// <remarks>TDengine 2.x 固定返回 5 个端口与 5 个 FQDN 槽位。</remarks>
public class RpcEpSet
{
    /// <summary>当前使用槽位</summary>
    public Byte InUse { get; set; }

    /// <summary>端点数量</summary>
    public Byte NumOfEps { get; set; }

    /// <summary>端口</summary>
    public UInt16[] Ports { get; set; } = new UInt16[5];

    /// <summary>FQDN</summary>
    public String[] Fqdns { get; set; } = new String[5];

    /// <summary>从缓冲区读取</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns>读取后的偏移</returns>
    public Int32 Read(Byte[] buffer, Int32 offset)
    {
        InUse = buffer[offset++];
        NumOfEps = buffer[offset++];

        Ports = new UInt16[5];
        for (var i = 0; i < 5; i++)
        {
            Ports[i] = TdBinary.ReadUInt16BE(buffer, offset);
            offset += 2;
        }

        Fqdns = new String[5];
        for (var i = 0; i < 5; i++)
        {
            Fqdns[i] = TdBinary.ReadString(buffer, offset, 128);
            offset += 128;
        }

        return offset;
    }
}