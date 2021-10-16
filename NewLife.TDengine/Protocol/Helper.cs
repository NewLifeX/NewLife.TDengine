using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace NewLife.TDengine.Protocol
{
    static class Helper
    {
        public static String ReadString(this BinaryReader reader, Int32 maxLength)
        {
            return reader.ReadBytes(maxLength).ToStr().TrimEnd('\0');
        }

        public static UInt32 ReadBigEndianInt(this BinaryReader reader) => reader.ReadBytes(4).ToUInt32(0, false);
    }
}
