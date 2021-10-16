using System;
using System.IO;
using System.Security.Cryptography;
using NewLife.Data;
using NewLife.Serialization;

/*
 typedef struct {
  char     version:4; // RPC version
  char     comp:4;    // compression algorithm, 0:no compression 1:lz4
  char     resflag:2; // reserved bits
  char     spi:3;     // security parameter index
  char     encrypt:3; // encrypt algorithm, 0: no encryption
  uint16_t tranId;    // transcation ID
  uint32_t linkUid;   // for unique connection ID assigned by client
  uint64_t ahandle;   // ahandle assigned by client 
  uint32_t sourceId;  // source ID, an index for connection list  
  uint32_t destId;    // destination ID, an index for connection list
  uint32_t destIp;    // destination IP address, for NAT scenario
  char     user[TSDB_UNI_LEN]; // user ID 
  uint16_t port;      // for UDP only, port may be changed
  char     empty[1];  // reserved
  uint8_t  msgType;   // message type  
  int32_t  msgLen;    // message length including the header iteslf
  uint32_t msgVer;
  int32_t  code;      // code in response message
  uint8_t  content[0]; // message body starts from here
} SRpcHead;
 */

namespace NewLife.TDengine.Protocol
{
    /// <summary>消息</summary>
    public class RpcHead : IAccessor
    {
        #region 属性
        /// <summary>版本</summary>
        public Byte Version { get; set; } = 1;

        /// <summary>压缩。1为lz4</summary>
        public Byte Compression { get; set; }

        /// <summary>安全参数索引</summary>
        public Byte Security { get; set; }

        /// <summary>加密算法</summary>
        public Byte Encrypt { get; set; }

        /// <summary>事务编号。请求方递增，响应与请求一致</summary>
        public UInt16 TranscationId { get; set; }

        /// <summary>唯一连接编号。请求组响应一致</summary>
        public UInt32 LinkUid { get; set; }

        /// <summary>客户端句柄。请求组响应一致</summary>
        public UInt64 Ahandle { get; set; }

        /// <summary>来源编号。我是谁，连接列表中的编号，取对方目标编号</summary>
        public UInt32 SourceId { get; set; }

        /// <summary>目标编号。发给谁，连接列表中的编号，取对方来源编号</summary>
        public UInt32 DestId { get; set; }

        /// <summary>目标IP。未发现使用</summary>
        public UInt32 DestIp { get; set; }

        /// <summary>用户名</summary>
        public String Username { get; set; }

        /// <summary>端口</summary>
        public UInt16 Port { get; set; }

        /// <summary>消息类型</summary>
        public MsgType Type { get; set; }

        //public Int32 Length { get; set; }

        /// <summary>消息版本</summary>
        public UInt32 MsgVersion { get; set; }

        /// <summary>编码</summary>
        public Int32 Code { get; set; }

        /// <summary>负载数据</summary>
        public Packet Payload { get; set; }

        internal String Secret { get; set; }

        /// <summary>时间戳。秒数</summary>
        public Int32 Timestamp { get; set; }

        /// <summary>签名部分。16字节MD5签名，md5(key+data+key)</summary>
        public Packet Digest { get; set; }
        #endregion

        #region 扩展属性
        /// <summary>是否响应</summary>
        public Boolean Reply => ((Int32)Type & 1) == 0;
        #endregion

        #region 构造
        /// <summary>友好字符串</summary>
        /// <returns></returns>
        public override String ToString() => Payload != null && Payload.Total > 0 ? Payload.ToStr() : base.ToString();
        #endregion

        #region 读写
        /// <summary>读取</summary>
        /// <param name="stream"></param>
        /// <param name="context"></param>
        /// <returns></returns>
        public Boolean Read(Stream stream, Object context = null)
        {
            var reader = context as BinaryReader ?? new BinaryReader(stream);

            var b = reader.ReadByte();
            Version = (Byte)(b & 0b00001111);
            Compression = (Byte)((b & 0b11110000) >> 4);

            b = reader.ReadByte();
            Security = (Byte)((b & 0b00011100) >> 2);
            Encrypt = (Byte)((b & 0b11100000) >> 5);

            TranscationId = reader.ReadBigEndianShort();
            LinkUid = reader.ReadUInt32();
            Ahandle = reader.ReadUInt64();

            SourceId = reader.ReadBigEndianInt();
            DestId = reader.ReadBigEndianInt();
            DestIp = reader.ReadUInt32();

            Username = reader.ReadString(24);

            Port = reader.ReadUInt16();

            reader.ReadByte();
            Type = (MsgType)reader.ReadByte();

            var len = (Int32)reader.ReadBigEndianInt() - 68;

            MsgVersion = reader.ReadUInt32();
            Code = reader.ReadInt32();

            if (len >= 0)
            {
                len -= 20;
                if (len >= 0) Payload = reader.ReadBytes(len);

                if (reader.BaseStream.Position < reader.BaseStream.Length)
                {
                    Timestamp = (Int32)reader.ReadBigEndianInt();
                    Digest = reader.ReadBytes(16);
                }
            }

            return true;
        }

        /// <summary>写入</summary>
        /// <param name="stream"></param>
        /// <param name="context"></param>
        /// <returns></returns>
        public Boolean Write(Stream stream, Object context = null)
        {
            var writer = context as BinaryWriter ?? new BinaryWriter(stream);
            var start = stream.Position;

            var b = (Version & 0b00001111) | (Compression << 4) & 0b11110000;
            writer.Write((Byte)b);

            b = (Security << 2) & 0b00011100 | (Encrypt << 5) & 0b11100000;
            writer.Write((Byte)b);

            writer.WriteBigEndian(TranscationId);
            writer.Write(LinkUid);
            writer.Write(Ahandle);

            writer.WriteBigEndian((Int32)SourceId);
            writer.WriteBigEndian((Int32)DestId);
            writer.Write(DestIp);

            writer.WriteString(Username, 24);

            writer.Write(Port);
            writer.Write((Byte)0);
            writer.Write((Byte)Type);

            var body = Payload;
            var len = 68;
            if (body != null) len += body.Total;
            len += 20;
            writer.WriteBigEndian(len);
            writer.Write(MsgVersion);
            writer.Write(Code);

            if (body != null) body.CopyTo(writer.BaseStream);

            writer.WriteBigEndian(Timestamp);

            // 签名
            var md5 = MD5.Create();
            stream.Position = start;
            var data = stream.ReadBytes();
            //var dig= md5.ComputeHash(stream);
            var key = Secret.ToHex();
            md5.TransformBlock(key, 0, key.Length, null, 0);
            md5.TransformBlock(data, 0, data.Length, null, 0);
            md5.TransformFinalBlock(key, 0, key.Length);
            writer.Write(md5.Hash);

            return true;
        }

        #endregion
    }
}