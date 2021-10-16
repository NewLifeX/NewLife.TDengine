using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using NewLife;
using NewLife.TDengine.Protocol;
using Xunit;

namespace XUnitTestTDengine
{
    public class MessageTests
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
        public void Read(String name)
        {
            var buf = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols." + name)?.ReadBytes();
            Assert.NotNull(buf);
            Assert.True(buf.Length > 0);

            var msg = new Message();
            var rs = msg.Read(new MemoryStream(buf));
            Assert.True(rs);

            Assert.Equal(1, msg.Version);
            Assert.Equal(0, msg.Compression);
            //Assert.Equal(1, msg.Security);
            Assert.Equal(0, msg.Encrypt);

            Assert.True(msg.TranscationId > 0);
            Assert.True(msg.LinkUid > 0);
            Assert.True(msg.Ahandle > 0);

            Assert.NotEqual(0, (Int32)msg.SourceId);
            //Assert.Equal(0, (Int32)msg.DestId);
            Assert.Equal(0, (Int32)msg.DestIp);

            if (name.Contains("_rsp") || name.Contains("_response"))
                Assert.Empty(msg.Username);
            else
                Assert.Equal("root", msg.Username);

            //Assert.Equal(6030, msg.Port);
        }


        [Theory]
        [InlineData("connect_request.bin", "connect_response.bin")]
        [InlineData("createtable_request.bin", "createtable_response.bin")]
        [InlineData("query_req1.bin", "query_rsp1.bin")]
        public void ReadTranscation(String request, String response)
        {
            var buf1 = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols." + request)?.ReadBytes();
            var buf2 = Assembly.GetExecutingAssembly().GetManifestResourceStream(GetType(), "protocols." + response)?.ReadBytes();

            var req = new Message();
            var rs = req.Read(new MemoryStream(buf1));
            Assert.True(rs);

            var rsp = new Message();
            var rs2 = req.Read(new MemoryStream(buf1));
            Assert.True(rs2);

            //Assert.Equal(req.TranscationId, rsp.TranscationId);
            Assert.NotEqual(0, req.TranscationId);
            Assert.Equal(0, rsp.TranscationId);
        }
    }
}