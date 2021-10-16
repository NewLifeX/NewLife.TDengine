using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Xunit;

namespace XUnitTestTDengine
{
    public class RpcTests
    {
        [Fact]
        public void Test1()
        {
            var asm = Assembly.GetExecutingAssembly();
            var names = asm.GetManifestResourceNames();
            names = names.Where(e => e.Contains("protocols") && e.EndsWith(".bin")).ToArray();
            Assert.True(names.Length > 0);
        }
    }
}