using System;
using System.Collections.Generic;
using System.IO;
using NewLife.Collections;
using NewLife.Data;
using NewLife.Log;
using NewLife.Messaging;
using NewLife.Serialization;

namespace NewLife.TDengine.Protocol
{
    /// <summary>命令</summary>
    public class Command : IAccessor, IMessage
    {
        #region 属性
        /// <summary>头部</summary>
        public RpcHead Header { get; set; }

        /// <summary>主体</summary>
        public Packet Payload { get; set; }
        #endregion

        #region 扩展属性
        /// <summary>是否响应</summary>
        public Boolean Reply => Header != null && (((Int32)Header.Type & 1) == 0);

        /// <summary></summary>
        public Boolean OneWay => throw new NotImplementedException();

        /// <summary></summary>
        public Boolean Error { get => throw new NotImplementedException(); set => throw new NotImplementedException(); }
        #endregion

        #region 读写
        /// <summary>从数据流中读取</summary>
        /// <param name="stream"></param>
        /// <param name="context"></param>
        /// <returns></returns>
        public Boolean Read(Stream stream, Object context = null)
        {
            try
            {
                var msg = new RpcHead();
                if (!msg.Read(stream, context)) return false;

                Header = msg;
                Payload = msg.Payload;
            }
            catch
            {
                XTrace.WriteLine("序列化错误！");
                return false;
            }

            return true;
        }

        /// <summary>写入命令到数据流</summary>
        /// <param name="stream"></param>
        /// <param name="context"></param>
        /// <returns></returns>
        public Boolean Write(Stream stream, Object context = null)
        {
            var msg = Header;
            if (msg.Payload == null) msg.Payload = Payload;

            return msg.Write(stream, context);
        }

        /// <summary>命令转字节数组</summary>
        /// <returns></returns>
        public Packet ToPacket()
        {
            var ms = new MemoryStream();
            Write(ms, null);
            ms.Position = 0;

            return new Packet(ms);
        }

        /// <summary>创建响应</summary>
        /// <returns></returns>
        public IMessage CreateReply()
        {
            if (Header == null || Reply) throw new Exception("不能创建响应命令");

            var msg = Header;
            var head = new RpcHead
            {
                Version = msg.Version,

                TranscationId = msg.TranscationId,
                LinkUid = msg.LinkUid,
                Ahandle = msg.Ahandle,

                SourceId = msg.DestId,
                DestId = msg.SourceId,

                Type = msg.Type + 1,
            };

            var cmd = new Command
            {
                Header = head,
            };

            return cmd;
        }

        Boolean IMessage.Read(Packet pk) => Read(pk.GetStream());
        #endregion

        #region 辅助
        /// <summary>友好字符串</summary>
        /// <returns></returns>
        public override String ToString()
        {
            var h = Header;
            if (h == null) return base.ToString();

            var sb = Pool.StringBuilder.Get();
            // 请求与响应
            if (Reply)
            {
                sb.Append('#');
                sb.Append(Header.Type + "");
            }
            else
            {
                sb.Append(Header?.Type + "");
            }

            var pk = Payload;
            sb.AppendFormat("[{0}]", Payload?.Total);

            return sb.Put(true);
        }
        #endregion
    }
}