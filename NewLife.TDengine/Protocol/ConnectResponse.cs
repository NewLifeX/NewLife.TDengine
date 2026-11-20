namespace NewLife.TDengine.Protocol;

/// <summary>连接响应</summary>
/// <remarks>对应 TDengine 2.x <c>SConnectRsp</c>。</remarks>
public class ConnectResponse
{
    /// <summary>账户编号</summary>
    public String AcctId { get; set; } = String.Empty;

    /// <summary>服务端版本</summary>
    public String ServerVersion { get; set; } = String.Empty;

    /// <summary>集群编号</summary>
    public String ClusterId { get; set; } = String.Empty;

    /// <summary>写权限</summary>
    public Byte WriteAuth { get; set; }

    /// <summary>超级权限</summary>
    public Byte SuperAuth { get; set; }

    /// <summary>连接编号</summary>
    public Int32 ConnectId { get; set; }

    /// <summary>端点集合</summary>
    public RpcEpSet? EpSet { get; set; }

    /// <summary>读取负载</summary>
    /// <param name="buffer">负载</param>
    /// <returns></returns>
    public Boolean Read(Byte[] buffer)
    {
        if (buffer == null || buffer.Length < 71) return false;

        AcctId = TdBinary.ReadString(buffer, 0, 11);
        ServerVersion = TdBinary.ReadString(buffer, 11, 12);
        ClusterId = TdBinary.ReadString(buffer, 23, 40);
        WriteAuth = buffer[63];
        SuperAuth = buffer[64];
        ConnectId = TdBinary.ReadInt32LE(buffer, 67);

        EpSet = new RpcEpSet();
        EpSet.Read(buffer, 71);
        return true;
    }
}