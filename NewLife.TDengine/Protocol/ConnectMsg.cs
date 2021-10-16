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

            ClientVersion = reader.ReadBytes(12).ToStr().TrimEnd('\0');
            MsgVersion = reader.ReadBytes(12).ToStr().TrimEnd('\0');
            Db = reader.ReadBytes(11 + 33 + 193).ToStr().TrimEnd('\0');
            AppName = reader.ReadBytes(24).ToStr().TrimEnd('\0');
            ProcessId = (Int32)reader.ReadBigEndianInt();

            return true;
        }

        public Boolean Write(Stream stream, Object context)
        {
            var writer = context as BinaryWriter ?? new BinaryWriter(stream);

            writer.Write(ClientVersion.PadRight(12 - ClientVersion.Length, '\0'));
            writer.Write(MsgVersion.PadRight(12 - MsgVersion.Length, '\0'));
            writer.Write(Db.PadRight(11 + 33 + 193 - Db.Length, '\0'));
            writer.Write(AppName.PadRight(24 - AppName.Length, '\0'));
            writer.Write(ProcessId);

            return true;
        }

        #endregion
    }
}
