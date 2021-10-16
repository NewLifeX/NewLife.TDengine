using System;
using System.IO;
using NewLife.Security;
using NewLife.Serialization;

namespace NewLife.TDengine.Protocol
{
    /// <summary>连接消息</summary>
    /// <remarks>
    /// taosmsg.h -> line 334
    /// </remarks>
    public class ConnectMsg : IAccessor
    {
        #region 属性
        /// <summary>客户端版本</summary>
        public String ClientVersion { get; set; }

        /// <summary>消息版本</summary>
        public String MsgVersion { get; set; }

        /// <summary>数据库</summary>
        public String Db { get; set; }

        /// <summary>应用名</summary>
        public String AppName { get; set; }

        /// <summary>进程</summary>
        public Int32 ProcessId { get; set; }
        #endregion

        #region 读写
        /// <summary>读取</summary>
        /// <param name="stream"></param>
        /// <param name="context"></param>
        /// <returns></returns>
        public Boolean Read(Stream stream, Object context)
        {
            var reader = context as BinaryReader ?? new BinaryReader(stream);

            ClientVersion = reader.ReadString(12);
            MsgVersion = reader.ReadString(12);
            Db = reader.ReadString(11 + 33 + 193);
            AppName = reader.ReadString(24);
            ProcessId = reader.ReadInt32();
            //ProcessId = (Int32)reader.ReadBigEndianInt();

            return true;
        }

        /// <summary>写入</summary>
        /// <param name="stream"></param>
        /// <param name="context"></param>
        /// <returns></returns>
        public Boolean Write(Stream stream, Object context)
        {
            var writer = context as BinaryWriter ?? new BinaryWriter(stream);

            writer.WriteString(ClientVersion, 12);
            writer.WriteString(MsgVersion, 12);
            writer.WriteString(Db, 11 + 33 + 193);
            writer.WriteString(AppName, 24);
            writer.Write(ProcessId);

            //writer.Write(Rand.NextBytes(20));
            //var buf = "616b-0679-612d-14d7-8540-c8f5-5508-1dac-c47b-f345".ToHex();
            //writer.Write(buf);

            return true;
        }

        #endregion
    }
}
