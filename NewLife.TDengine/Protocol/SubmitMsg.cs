using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NewLife.Data;
using NewLife.Serialization;

namespace NewLife.TDengine.Protocol
{
    /// <summary>提交消息</summary>
    class SubmitMsg : IAccessor
    {
        #region 属性
        public Int32 ContendLength { get; set; }

        public Int32 VgId { get; set; }

        public Int32 Length { get; set; }

        public Int32 NumberOfBlocks { get; set; }

        public Packet Blocks { get; set; }
        #endregion

        #region 读写
        public Boolean Read(Stream stream, Object context)
        {
            var reader = context as BinaryReader ?? new BinaryReader(stream);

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
