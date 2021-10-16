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

        public static void WriteString(this BinaryWriter writer, String str, Int32 maxLength)
        {
            //if (str.Length > maxLength) str = str.Substring(0, maxLength);
            //if (str.Length < maxLength) str = str.PadRight(maxLength, '\0');

            var buf = str.GetBytes();
            if (buf.Length >= maxLength)
                writer.Write(buf, 0, maxLength);
            else
            {
                writer.Write(buf, 0, buf.Length);
                writer.Write(new Byte[maxLength - buf.Length]);
            }
        }

        public static UInt32 ReadBigEndianInt(this BinaryReader reader) => reader.ReadBytes(4).ToUInt32(0, false);

        public static UInt16 ReadBigEndianShort(this BinaryReader reader) => reader.ReadBytes(2).ToUInt16(0, false);

        public static void WriteBigEndian(this BinaryWriter writer, Int32 value) => writer.Write(value.GetBytes(false));

        public static void WriteBigEndian(this BinaryWriter writer, UInt16 value) => writer.Write(value.GetBytes(false));
    }
}
