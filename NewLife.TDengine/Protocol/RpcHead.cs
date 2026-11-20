using System.Security.Cryptography;

namespace NewLife.TDengine.Protocol;

/// <summary>RPC 头</summary>
/// <remarks>
/// 按 TDengine 2.x <c>SRpcHead</c> 实现，固定 68 字节；其后跟随负载、4 字节时间戳与 16 字节 MD5 签名。
/// </remarks>
public class RpcHead
{
    /// <summary>头部长度</summary>
    public const Int32 HeaderSize = 68;

    /// <summary>协议版本</summary>
    public Byte Version { get; set; } = 1;

    /// <summary>压缩算法。0 不压缩，1 LZ4</summary>
    public Byte Compression { get; set; }

    /// <summary>安全参数索引</summary>
    public Byte Security { get; set; }

    /// <summary>加密算法</summary>
    public Byte Encrypt { get; set; }

    /// <summary>事务编号</summary>
    public UInt16 TranscationId { get; set; }

    /// <summary>连接唯一编号</summary>
    public UInt32 LinkUid { get; set; }

    /// <summary>客户端句柄</summary>
    public UInt64 Ahandle { get; set; }

    /// <summary>来源编号</summary>
    public UInt32 SourceId { get; set; }

    /// <summary>目标编号</summary>
    public UInt32 DestId { get; set; }

    /// <summary>目标 IP</summary>
    public UInt32 DestIp { get; set; }

    /// <summary>用户名</summary>
    public String? Username { get; set; }

    /// <summary>端口</summary>
    public UInt16 Port { get; set; }

    /// <summary>消息类型</summary>
    public MsgType Type { get; set; }

    /// <summary>消息版本</summary>
    public UInt32 MsgVersion { get; set; }

    /// <summary>响应码</summary>
    public Int32 Code { get; set; }

    /// <summary>负载</summary>
    public Byte[]? Payload { get; set; }

    /// <summary>时间戳。秒</summary>
    public Int32 Timestamp { get; set; }

    /// <summary>MD5 签名</summary>
    public Byte[]? Digest { get; set; }

    /// <summary>密码 MD5 十六进制串，用于计算签名</summary>
    public String? Secret { get; set; }

    /// <summary>是否响应</summary>
    public Boolean Reply => ((Int32)Type & 1) == 0;

    /// <summary>写入完整帧</summary>
    /// <returns></returns>
    public Byte[] Write()
    {
        var body = Payload ?? new Byte[0];
        var length = HeaderSize + body.Length + 20;
        var frame = new Byte[length];

        frame[0] = (Byte)((Version & 0x0F) | ((Compression & 0x0F) << 4));
        frame[1] = (Byte)(((Security & 0x07) << 2) | ((Encrypt & 0x07) << 5));
        TdBinary.WriteUInt16BE(frame, 2, TranscationId);
        TdBinary.WriteUInt32LE(frame, 4, LinkUid);
        TdBinary.WriteUInt64LE(frame, 8, Ahandle);
        TdBinary.WriteInt32BE(frame, 16, (Int32)SourceId);
        TdBinary.WriteInt32BE(frame, 20, (Int32)DestId);
        TdBinary.WriteUInt32LE(frame, 24, DestIp);
        TdBinary.WriteString(frame, 28, 24, Username);
        TdBinary.WriteUInt16LE(frame, 52, Port);
        frame[54] = 0;
        frame[55] = (Byte)Type;
        TdBinary.WriteInt32BE(frame, 56, length);
        TdBinary.WriteUInt32LE(frame, 60, MsgVersion);
        TdBinary.WriteInt32LE(frame, 64, Code);

        Buffer.BlockCopy(body, 0, frame, HeaderSize, body.Length);

        var timestampOffset = HeaderSize + body.Length;
        TdBinary.WriteInt32BE(frame, timestampOffset, Timestamp);

        var digest = Digest ?? ComputeDigest(frame, timestampOffset, Secret);
        Buffer.BlockCopy(digest, 0, frame, timestampOffset + 4, 16);

        return frame;
    }

    /// <summary>读取完整帧</summary>
    /// <param name="frame">帧数据</param>
    /// <returns></returns>
    public Boolean Read(Byte[] frame)
    {
        if (frame == null || frame.Length < HeaderSize) return false;

        Version = (Byte)(frame[0] & 0x0F);
        Compression = (Byte)((frame[0] & 0xF0) >> 4);
        Security = (Byte)((frame[1] & 0x1C) >> 2);
        Encrypt = (Byte)((frame[1] & 0xE0) >> 5);
        TranscationId = TdBinary.ReadUInt16BE(frame, 2);
        LinkUid = TdBinary.ReadUInt32LE(frame, 4);
        Ahandle = TdBinary.ReadUInt64LE(frame, 8);
        SourceId = (UInt32)TdBinary.ReadInt32BE(frame, 16);
        DestId = (UInt32)TdBinary.ReadInt32BE(frame, 20);
        DestIp = TdBinary.ReadUInt32LE(frame, 24);
        Username = TdBinary.ReadString(frame, 28, 24);
        Port = TdBinary.ReadUInt16LE(frame, 52);
        Type = (MsgType)frame[55];
        var length = TdBinary.ReadInt32BE(frame, 56);
        MsgVersion = TdBinary.ReadUInt32LE(frame, 60);
        Code = TdBinary.ReadInt32LE(frame, 64);

        var payloadLength = length - HeaderSize - 20;
        if (payloadLength < 0) payloadLength = 0;
        if (HeaderSize + payloadLength > frame.Length) payloadLength = frame.Length - HeaderSize;

        if (payloadLength > 0)
        {
            Payload = new Byte[payloadLength];
            Buffer.BlockCopy(frame, HeaderSize, Payload, 0, payloadLength);
        }
        else
        {
            Payload = new Byte[0];
        }

        var timestampOffset = HeaderSize + payloadLength;
        if (timestampOffset + 20 <= frame.Length)
        {
            Timestamp = TdBinary.ReadInt32BE(frame, timestampOffset);
            Digest = new Byte[16];
            Buffer.BlockCopy(frame, timestampOffset + 4, Digest, 0, 16);
        }

        return true;
    }

    private static Byte[] ComputeDigest(Byte[] data, Int32 length, String? secret)
    {
        var key = secret.IsNullOrEmpty() ? new Byte[0] : secret.ToHex();

        using var md5 = MD5.Create();
        md5.TransformBlock(key, 0, key.Length, null, 0);
        md5.TransformBlock(data, 0, length, null, 0);
        md5.TransformFinalBlock(key, 0, key.Length);

        return md5.Hash ?? new Byte[16];
    }

    /// <summary>友好字符串</summary>
    /// <returns></returns>
    public override String ToString() => $"{Type} len={Payload?.Length ?? 0} code={Code}";
}