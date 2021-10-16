using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NewLife.Log;
using NewLife.TDengine;
using Xunit;

namespace XUnitTestTDengine
{
    public class TdClientTests
    {
        [Fact]
        public async void TestConnect()
        {
            var client = new TdClient
            {
                Server = "udp://gz01.newlifex.com:6030",
                //Version = "2.2.0.5",
                //AppName = @"C:\TDengine\taos",
                //AppName = @"D:\X\Src\BinXCodeTest\net5.0",
                //_pid = 0x302e3574,

                Log = XTrace.Log,
            };

            var rs = await client.ConnectAsync();
            Assert.NotNull(rs);
        }
    }
}