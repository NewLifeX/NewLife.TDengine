using System;
using System.IO;
using NewLife.Serialization;

namespace NewLife.TDengine.Protocol
{
    /// <summary>连接消息</summary>
    /// <remarks>
    /// taosmsg.h -> line 334
    /// </remarks>
    internal class ConnectMsg : IAccessor
    {
        #region 属性
        /// <summary>客户端版本</summary>
        public String ClientVersion { get; set; }

        public String MsgVersion { get; set; }

        public String Db { get; set; }

        public String AppName { get; set; }

        public Int32 ProcessId { get; set; }
        #endregion

        #region 读写
        public Boolean Read(Stream stream, Object context)
        {
            var reader = context as BinaryReader ?? new BinaryReader(stream);

            ClientVersion = reader.ReadString(12);
            MsgVersion = reader.ReadString(12);
            Db = reader.ReadString(11 + 33 + 193);
            AppName = reader.ReadString(28);
            ProcessId = reader.ReadInt32();
            //ProcessId = (Int32)reader.ReadBigEndianInt();

            return true;
        }

        public Boolean Write(Stream stream, Object context)
        {
            var writer = context as BinaryWriter ?? new BinaryWriter(stream);

            writer.WriteString(ClientVersion, 12);
            writer.WriteString(MsgVersion, 12);
            writer.WriteString(Db, 11 + 33 + 193);
            writer.WriteString(AppName, 28);
            writer.Write(ProcessId);

            return true;
        }

        #endregion
    }
}
