using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using NewLife;
using NewLife.Log;
using NewLife.TDengine.Protocol;
using Xunit;

namespace XUnitTestTDengine
{
    public class RpcHeadTests
    {
        [Fact]
        public void Test1()
        {
            var asm = Assembly.GetExecutingAssembly();
            var names = asm.GetManifestResourceNames();
            names = names.Where(e => e.Contains("protocols") && e.EndsWith(".bin")).ToArray();
            Assert.True(names.Length > 0);
        }

        private Byte[] GetBin(String name)
        {
            var asm = Assembly.GetExecutingAssembly();
            var names = asm.GetManifestResourceNames();
            names = names.Where(e => e.Contains("protocols") && e.EndsWith(".bin")).ToArray();
            var nn = names.FirstOrDefault(e => e.Contains(name));
            if (nn == null) return null;

            return asm.GetManifestResourceStream(name).ReadBytes();
        }

        [Theory]
        [InlineData("connect_request.bin")]
        [InlineData("connect_response.bin")]
        [InlineData("createtable_request.bin")]
        [InlineData("createtable_response.bin")]
        [InlineData("query_req1.bin")]
        [InlineData("query_rsp1.bin")]
        [InlineData("query_req2.bin")]
        [InlineData("query_rsp2.bin")]
        [InlineData("query_req3.bin")]
        [InlineData("query_rsp3.bin")]
        [InlineData("query_req4.bin")]
        [InlineData("query_rsp4.bin")]
        [InlineData("supertable_req1.bin")]
        [InlineData("supertable_rsp1.bin")]
        public void Read(String name)
        {
            XTrace.WriteLine("Read {0}", name);

            var buf = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols." + name)?.ReadBytes();
            Assert.NotNull(buf);
            Assert.True(buf.Length > 0);

            var msg = new RpcHead();
            var rs = msg.Read(new MemoryStream(buf));
            Assert.True(rs);

            Assert.Equal(1, msg.Version);
            Assert.Equal(0, msg.Compression);
            //Assert.Equal(1, msg.Security);
            Assert.Equal(0, msg.Encrypt);

            Assert.True(msg.TranscationId > 0);
            Assert.True(msg.LinkUid > 0);
            Assert.True(msg.Ahandle > 0);
            //XTrace.WriteLine("TranscationId: {0}", msg.TranscationId);
            //XTrace.WriteLine("LinkUid: {0}", msg.LinkUid);
            //XTrace.WriteLine("Ahandle: {0}", msg.Ahandle);

            Assert.NotEqual(0, (Int32)msg.SourceId);
            //Assert.Equal(0, (Int32)msg.DestId);
            Assert.Equal(0, (Int32)msg.DestIp);

            //XTrace.WriteLine("SourceId: {0}", msg.SourceId);
            //XTrace.WriteLine("DestId: {0}", msg.DestId);
            //XTrace.WriteLine("DestIp: {0}", msg.DestIp);
            //var ip = new IPAddress(msg.DestIp);
            //XTrace.WriteLine("ip: {0}", ip);

            if (name.Contains("_rsp") || name.Contains("_response"))
            {
                Assert.Empty(msg.Username);
            }
            else
            {
                Assert.Equal("root", msg.Username);
            }

            //Assert.Equal(6030, msg.Port);
            Assert.Equal(0, msg.Port);

            XTrace.WriteLine("Type: {0}", msg.Type);
            //XTrace.WriteLine(msg.Payload?.ToStr());

            XTrace.WriteLine(" ");
        }

        [Theory]
        [InlineData("connect_request.bin", "connect_response.bin")]
        [InlineData("createtable_request.bin", "createtable_response.bin")]
        [InlineData("query_req1.bin", "query_rsp1.bin")]
        [InlineData("supertable_req1.bin", "supertable_rsp1.bin")]
        public void Pair(String request, String response)
        {
            var buf1 = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols." + request)?.ReadBytes();
            var buf2 = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols." + response)?.ReadBytes();

            var req = new RpcHead();
            var rs = req.Read(new MemoryStream(buf1));
            Assert.True(rs);

            var rsp = new RpcHead();
            var rs2 = rsp.Read(new MemoryStream(buf2));
            Assert.True(rs2);

            Assert.Equal(req.TranscationId, rsp.TranscationId);
            Assert.Equal(req.LinkUid, rsp.LinkUid);
            Assert.Equal(req.Ahandle, rsp.Ahandle);

            Assert.Equal(req.SourceId, rsp.DestId);
            //Assert.Equal(0, (Int32)req.DestId);
            //Assert.NotEqual(0, (Int32)rsp.SourceId);
        }

        [Fact]
        public void TestConnect()
        {
            var buf = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols.connect_request.bin")?.ReadBytes();
            var msg = new RpcHead();
            var rs = msg.Read(new MemoryStream(buf));
            Assert.True(rs);
            Assert.Equal(MsgType.Connect, msg.Type);

            var cm = new ConnectMsg();
            rs = cm.Read(msg.Payload.GetStream(), null);
            Assert.True(rs);

            Assert.Equal("2.2.0.5", cm.ClientVersion);
            Assert.Equal("", cm.MsgVersion);
            Assert.Equal("db", cm.Db);
            Assert.Equal(@"D:\X\Src\BinXCodeTest\ne", cm.AppName);
            //Assert.Equal(0, cm.ProcessId);
        }
    }
}