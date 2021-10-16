using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NewLife.Serialization;

namespace NewLife.TDengine.Protocol
{
    /// <summary>连接响应</summary>
    internal class ConnectResponse : IAccessor
    {
        #region 属性
        public String AcctId { get; set; }

        public String ServerVersion { get; set; }

        public String ClusterId { get; set; }

        public Byte WriteAuth { get; set; }

        public Byte SuperAuth { get; set; }

        public Int32 ConnectId { get; set; }

        public RpcEpSet EpSet { get; set; }
        #endregion

        #region 读写
        public Boolean Read(Stream stream, Object context)
        {
            var reader = context as BinaryReader ?? new BinaryReader(stream);

            AcctId = reader.ReadString(11);
            ServerVersion = reader.ReadString(12);
            ClusterId = reader.ReadString(40);
            WriteAuth = reader.ReadByte();
            SuperAuth = reader.ReadByte();

            reader.BaseStream.Seek(2, SeekOrigin.Current);

            ConnectId = reader.ReadInt32();

            EpSet = new RpcEpSet();
            EpSet.Read(stream, reader);

            return true;
        }

        public Boolean Write(Stream stream, Object context)
        {
            var writer = context as BinaryWriter ?? new BinaryWriter(stream);

            return true;
        }

        #endregion
    }
}
