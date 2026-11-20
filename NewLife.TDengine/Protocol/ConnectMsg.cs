namespace NewLife.TDengine.Protocol;

/// <summary>连接消息</summary>
/// <remarks>对应 TDengine 2.x <c>SConnectMsg</c>。</remarks>
public class ConnectMsg
{
    /// <summary>客户端版本</summary>
    public String ClientVersion { get; set; } = "2.2.0.5";

    /// <summary>消息版本</summary>
    public String MsgVersion { get; set; } = String.Empty;

    /// <summary>数据库</summary>
    public String Db { get; set; } = String.Empty;

    /// <summary>应用名</summary>
    public String AppName { get; set; } = String.Empty;

    /// <summary>进程编号</summary>
    public Int32 ProcessId { get; set; }

    /// <summary>负载长度</summary>
    public const Int32 Length = 12 + 12 + 237 + 24 + 4;

    /// <summary>写入负载</summary>
    /// <returns></returns>
    public Byte[] Write()
    {
        var buffer = new Byte[Length];
        TdBinary.WriteString(buffer, 0, 12, ClientVersion);
        TdBinary.WriteString(buffer, 12, 12, MsgVersion);
        TdBinary.WriteString(buffer, 24, 237, Db);
        TdBinary.WriteString(buffer, 261, 24, AppName);
        TdBinary.WriteInt32LE(buffer, 285, ProcessId);
        return buffer;
    }

    /// <summary>读取负载</summary>
    /// <param name="buffer">负载</param>
    /// <returns></returns>
    public Boolean Read(Byte[] buffer)
    {
        if (buffer == null || buffer.Length < Length) return false;

        ClientVersion = TdBinary.ReadString(buffer, 0, 12);
        MsgVersion = TdBinary.ReadString(buffer, 12, 12);
        Db = TdBinary.ReadString(buffer, 24, 237);
        AppName = TdBinary.ReadString(buffer, 261, 24);
        ProcessId = TdBinary.ReadInt32LE(buffer, 285);
        return true;
    }
}