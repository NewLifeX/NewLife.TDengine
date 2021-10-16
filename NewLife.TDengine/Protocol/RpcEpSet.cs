using System;
using System.IO;
using NewLife.Serialization;

namespace NewLife.TDengine.Protocol
{
    internal class RpcEpSet : IAccessor
    {
        #region 属性
        public Byte InUse { get; set; }

        public Byte NumOfEps { get; set; }

        public UInt16[] Ports { get; set; }

        public String[] Fqdns { get; set; }
        #endregion

        #region 读写
        public Boolean Read(Stream stream, Object context)
        {
            var reader = context as BinaryReader ?? new BinaryReader(stream);

            InUse = reader.ReadByte();
            NumOfEps = reader.ReadByte();

            Ports = new UInt16[5];
            Fqdns = new String[5];
            for (var i = 0; i < 5; i++)
            {
                Ports[i] = reader.ReadBigEndianShort();
            }
            for (var i = 0; i < 5; i++)
            {
                Fqdns[i] = reader.ReadString(128);
            }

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
