using LmpCommon;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class ServerAddressTest
    {
        [DataTestMethod]
        [DataRow("lmp://127.0.0.1:8931", "127.0.0.1", 8931)]
        [DataRow("lmp://127.0.0.1", "127.0.0.1", 8800)]
        [DataRow("lmp://ksp.example.com:9000", "ksp.example.com", 9000)]
        [DataRow("lmp://[::1]:9000", "::1", 9000)]
        public void ReadsHostAndPort(string text, string expectedHost, int expectedPort)
        {
            Assert.IsTrue(ServerAddress.TryParse(text, out var host, out var port));
            Assert.AreEqual(expectedHost, host);
            Assert.AreEqual(expectedPort, port);
        }

        [DataTestMethod]
        [DataRow("127.0.0.1:8931")]
        [DataRow("http://127.0.0.1")]
        [DataRow("lmp://127.0.0.1:port")]
        [DataRow("")]
        public void RefusesOtherText(string text) => Assert.IsFalse(ServerAddress.TryParse(text, out _, out _));
    }
}
