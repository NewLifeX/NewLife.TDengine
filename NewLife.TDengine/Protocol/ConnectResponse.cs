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
