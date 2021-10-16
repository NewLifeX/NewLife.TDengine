using System;
using System.Threading;
using System.Threading.Tasks;
using NewLife.Log;
using NewLife.Net;
using NewLife.TDengine.Protocol;
using NewLife.Serialization;
using NewLife.Data;
using System.Reflection;
using System.Diagnostics;
using NewLife.Security;
#if !NET4
using TaskEx = System.Threading.Tasks.Task;
#endif

namespace NewLife.TDengine
{
    /// <summary>TD客户端</summary>
    /// <remarks>
    /// 维护到一个集群的客户端连接，内部采用负载均衡调度算法。
    /// </remarks>
    public class TdClient : DisposeBase
    {
        #region 属性
        /// <summary>服务端地址</summary>
        public String Server { get; set; }

        /// <summary>版本</summary>
        public String Version { get; set; } = "2.2.0.5";

        /// <summary>数据库</summary>
        public String Db { get; set; } = "db";

        /// <summary>应用</summary>
        public String AppName { get; set; }

        /// <summary>用户名</summary>
        public String Username { get; set; } = "root";

        public String Password { get; set; } = "taosdata";

        /// <summary>名称</summary>
        public String Name { get; set; }

        /// <summary>超时。默认3000ms</summary>
        public Int32 Timeout { get; set; } = 3_000;

        private ISocketClient _Client;
        internal Int32 _pid;
        #endregion

        #region 构造
        /// <summary>实例化客户端</summary>
        public TdClient()
        {
            //Version = Assembly.GetExecutingAssembly().GetName().Version + "";
            AppName = Assembly.GetEntryAssembly().GetName().Name;
            _pid = Process.GetCurrentProcess().Id;
        }

        /// <summary>销毁</summary>
        /// <param name="disposing"></param>
        protected override void Dispose(Boolean disposing)
        {
            base.Dispose(disposing);

            //_Pool.TryDispose();
            _Client.TryDispose();
        }
        #endregion

        #region 方法
        /// <summary>开始</summary>
        public async Task<ConnectResponse> ConnectAsync()
        {
            WriteLog("服务器地址：{0}", Server);

            EnsureCreate();

            var request = new ConnectMsg
            {
                ClientVersion = Version,
                MsgVersion = "",
                Db = Db,
                AppName = AppName,
                ProcessId = _pid,
            };
            var cmd = new Command
            {
                Header = new RpcHead
                {
                    Security = 1,
                    Type = MsgType.Connect,
                    Payload = request.ToPacket(),
                },
            };

            //var rs = await InvokeAsync(MsgType.Connect, request.ToPacket());
            var rs = await SendAsync(cmd);

            var response = new ConnectResponse();
            response.Read(rs.Payload?.GetStream(), null);

            return response;
        }

        /// <summary>确保创建连接</summary>
        protected void EnsureCreate()
        {
            var client = _Client;
            if (client != null && client.Active && !client.Disposed) return;
            lock (this)
            {
                client = _Client;
                if (client != null && client.Active && !client.Disposed) return;
                _Client = null;

                var uri = new NetUri(Server);
                WriteLog("正在连接[{0}]", uri);

                if (uri.Type == NetType.Unknown) uri.Type = NetType.Tcp;

                client = uri.CreateRemote();
                client.Log = Log;
                client.Timeout = Timeout;
                client.Add(new TdCodec { Timeout = 3_000 });

                // 关闭Tcp延迟以合并小包的算法，降低延迟
                if (client is TcpSession tcp) tcp.NoDelay = true;

                try
                {
                    if (client.Open())
                    {
                        client.Received += Client_Received;
                        _Client = client;
                    }
                }
                catch { }

                if (_Client == null) throw new XException("[{0}]集群所有地址连接失败！", Name);
            }
        }

        private Int32 g_id = 0x095c;
        private readonly UInt32 _linkid = (UInt32)Rand.Next();
        private readonly UInt64 _ahandler = 0x02;
        /// <summary>发送命令</summary>
        /// <param name="cmd"></param>
        /// <returns></returns>
        protected virtual async Task<Command> SendAsync(Command cmd)
        {
            var header = cmd.Header;
            if (header.TranscationId == 0) header.TranscationId = (UInt16)Interlocked.Increment(ref g_id);
            if (header.LinkUid == 0) header.LinkUid = _linkid;
            if (header.Ahandle == 0) header.Ahandle = _ahandler;
            if (header.SourceId == 0) header.SourceId = 1;
            if (!header.Reply && header.Username.IsNullOrEmpty()) header.Username = Username;
            if (header.MsgVersion == 0) header.MsgVersion = 0x00020200;

            header.Timestamp = DateTime.UtcNow.ToInt();
            header.Secret = Password.MD5();

            WriteLog("=> {0}", cmd);

            EnsureCreate();
            var client = _Client;
            try
            {
                var rs = await client.SendMessageAsync(cmd);

                WriteLog("<= {0}", rs as Command);

                return rs as Command;
            }
            catch
            {
                // 销毁，下次使用另一个地址
                client.TryDispose();

                throw;
            }
        }

        /// <summary>发送指定类型的命令</summary>
        internal virtual async Task<Command> InvokeAsync(MsgType type, Packet body, Boolean ignoreError = false)
        {
            var header = new RpcHead
            {
                Type = type,

                Payload = body,
            };

            var cmd = new Command
            {
                Header = header,
            };

            var rs = await SendAsync(cmd);

            //// 判断异常响应
            //if (!ignoreError && rs.Header != null && rs.Header.Code != 0)
            //{
            //    throw rs.Header.CreateException();
            //}

            return rs;
        }
        #endregion

        #region 接收数据
        private void Client_Received(Object sender, ReceivedEventArgs e)
        {
            var cmd = e.Message as Command;
            if (cmd == null || cmd.Reply) return;

            var rs = OnReceive(cmd);
            if (rs != null)
            {
                var ss = sender as ISocketRemote;
                ss.SendMessage(rs);
            }
        }

        /// <summary>收到命令时</summary>
        public event EventHandler<EventArgs<Command>> Received;

        /// <summary>收到命令</summary>
        /// <param name="cmd"></param>
        protected virtual Command OnReceive(Command cmd)
        {
            //var code = (cmd.Header.Flag & 1) == 0 ? (RequestCode)cmd.Header.Code + "" : (ResponseCode)cmd.Header.Code + "";

            //WriteLog("收到：Code={0} {1}", code, cmd.Header.ToJson());

            if (Received == null) return null;

            var e = new EventArgs<Command>(cmd);
            Received.Invoke(this, e);

            return e.Arg;
        }
        #endregion

        #region 日志
        /// <summary>日志</summary>
        public ILog Log { get; set; }

        /// <summary>写日志</summary>
        /// <param name="format"></param>
        /// <param name="args"></param>
        public void WriteLog(String format, params Object[] args) => Log?.Info($"[{Name}]{format}", args);
        #endregion
    }
}