using System.Text;

namespace NewLife.TDengine;

/// <summary>二进制读写辅助</summary>
/// <remarks>协议层需要同时处理大端与小端字段，统一放在这里，避免依赖平台字节序。</remarks>
public static class TdBinary
{
    /// <summary>读取大端 16 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns></returns>
    public static UInt16 ReadUInt16BE(Byte[] buffer, Int32 offset) => (UInt16)((buffer[offset] << 8) | buffer[offset + 1]);

    /// <summary>读取小端 16 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns></returns>
    public static UInt16 ReadUInt16LE(Byte[] buffer, Int32 offset) => (UInt16)(buffer[offset] | (buffer[offset + 1] << 8));

    /// <summary>读取大端 32 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns></returns>
    public static Int32 ReadInt32BE(Byte[] buffer, Int32 offset) => (buffer[offset] << 24) | (buffer[offset + 1] << 16) | (buffer[offset + 2] << 8) | buffer[offset + 3];

    /// <summary>读取小端 32 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns></returns>
    public static Int32 ReadInt32LE(Byte[] buffer, Int32 offset) => buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24);

    /// <summary>读取小端 32 位无符号整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns></returns>
    public static UInt32 ReadUInt32LE(Byte[] buffer, Int32 offset) => (UInt32)ReadInt32LE(buffer, offset);

    /// <summary>读取小端 64 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <returns></returns>
    public static UInt64 ReadUInt64LE(Byte[] buffer, Int32 offset)
    {
        var value = 0UL;
        for (var i = 7; i >= 0; i--) value = (value << 8) | buffer[offset + i];
        return value;
    }

    /// <summary>写入大端 16 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="value">值</param>
    public static void WriteUInt16BE(Byte[] buffer, Int32 offset, UInt16 value)
    {
        buffer[offset] = (Byte)(value >> 8);
        buffer[offset + 1] = (Byte)value;
    }

    /// <summary>写入小端 16 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="value">值</param>
    public static void WriteUInt16LE(Byte[] buffer, Int32 offset, UInt16 value)
    {
        buffer[offset] = (Byte)value;
        buffer[offset + 1] = (Byte)(value >> 8);
    }

    /// <summary>写入大端 32 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="value">值</param>
    public static void WriteInt32BE(Byte[] buffer, Int32 offset, Int32 value)
    {
        buffer[offset] = (Byte)(value >> 24);
        buffer[offset + 1] = (Byte)(value >> 16);
        buffer[offset + 2] = (Byte)(value >> 8);
        buffer[offset + 3] = (Byte)value;
    }

    /// <summary>写入小端 32 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="value">值</param>
    public static void WriteInt32LE(Byte[] buffer, Int32 offset, Int32 value)
    {
        buffer[offset] = (Byte)value;
        buffer[offset + 1] = (Byte)(value >> 8);
        buffer[offset + 2] = (Byte)(value >> 16);
        buffer[offset + 3] = (Byte)(value >> 24);
    }

    /// <summary>写入小端 32 位无符号整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="value">值</param>
    public static void WriteUInt32LE(Byte[] buffer, Int32 offset, UInt32 value) => WriteInt32LE(buffer, offset, unchecked((Int32)value));

    /// <summary>写入小端 64 位整数</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="value">值</param>
    public static void WriteUInt64LE(Byte[] buffer, Int32 offset, UInt64 value)
    {
        for (var i = 0; i < 8; i++) buffer[offset + i] = (Byte)(value >> (8 * i));
    }

    /// <summary>读取定长字符串</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="length">长度</param>
    /// <returns></returns>
    public static String ReadString(Byte[] buffer, Int32 offset, Int32 length)
    {
        var end = offset;
        var max = offset + length;
        while (end < max && buffer[end] != 0) end++;

        return Encoding.UTF8.GetString(buffer, offset, end - offset);
    }

    /// <summary>写入定长字符串</summary>
    /// <param name="buffer">缓冲区</param>
    /// <param name="offset">偏移</param>
    /// <param name="length">长度</param>
    /// <param name="value">值</param>
    public static void WriteString(Byte[] buffer, Int32 offset, Int32 length, String? value)
    {
        if (length <= 0) return;

        for (var i = 0; i < length; i++) buffer[offset + i] = 0;
        if (value.IsNullOrEmpty()) return;

        var bytes = Encoding.UTF8.GetBytes(value);
        var count = bytes.Length < length ? bytes.Length : length;
        Buffer.BlockCopy(bytes, 0, buffer, offset, count);
    }
}
