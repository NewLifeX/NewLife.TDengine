using System;
using System.Collections.Generic;
using System.Text;
using NewLife.Collections;
using NewLife.Data;
using NewLife.Log;

namespace NewLife.TDengine.Protocol
{
    /// <summary>消息</summary>
    public class Message
    {
        #region 属性
        public Byte Version { get; set; }

        public Byte Compression { get; set; }

        public Byte SecurityParameter { get; set; }

        public Byte Encrypt { get; set; }

        public UInt16 TranscationId { get; set; }

        public UInt32 LinkUid { get; set; }

        public Int64 Ahandle { get; set; }

        public UInt32 SourceId { get; set; }

        public UInt32 DestId { get; set; }

        public UInt32 DestIp { get; set; }

        public String Username { get; set; }

        public UInt16 Port { get; set; }

        public Byte Reserved { get; set; }

        public Byte Type { get; set; }

        public Int32 Length { get; set; }

        public UInt32 MsgVersion { get; set; }

        public Int32 Code { get; set; }

        public Packet Payload { get; set; }
        #endregion

        #region 构造
        /// <summary>友好字符串</summary>
        /// <returns></returns>
        public override String ToString() => Payload != null && Payload.Total > 0 ? Payload.ToStr() : base.ToString();
        #endregion

        #region 方法
        /// <summary>获取属性</summary>
        /// <returns></returns>
        public String GetProperties()
        {
            var sb = Pool.StringBuilder.Get();

            //if (!Tags.IsNullOrEmpty()) sb.AppendFormat("{0}\u0001{1}\u0002", "TAGS", Tags);
            //if (!Keys.IsNullOrEmpty()) sb.AppendFormat("{0}\u0001{1}\u0002", "KEYS", Keys);
            //if (DelayTimeLevel > 0) sb.AppendFormat("{0}\u0001{1}\u0002", "DELAY", DelayTimeLevel);
            //sb.AppendFormat("{0}\u0001{1}\u0002", "WAIT", WaitStoreMsgOK);

            return sb.Put(true);
        }

        /// <summary>设置数据</summary>
        /// <param name="properties"></param>
        public void SetProperties(String properties)
        {
            if (properties.IsNullOrEmpty()) return;
            var dic = properties.SplitAsDictionaryT('\u0001', '\u0002');

            //if (dic.TryGetValue(nameof(Tags), out var str)) Tags = str;
            //if (dic.TryGetValue(nameof(Keys), out str)) Keys = str;
            //if (dic.TryGetValue("DELAY", out str)) DelayTimeLevel = str.ToInt();
            //if (dic.TryGetValue("WAIT", out str)) WaitStoreMsgOK = str.ToBoolean();
        }
        #endregion
    }
}