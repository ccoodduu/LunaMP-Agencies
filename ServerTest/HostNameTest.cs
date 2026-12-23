using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Web.Handlers;

namespace ServerTest
{
    /// <summary>
    /// Under which names the website answers.
    /// </summary>
    [TestClass]
    public class HostNameTest
    {
        [DataTestMethod]
        [DataRow("localhost", "", true)]
        [DataRow("localhost:8900", "", true)]
        [DataRow("127.0.0.1:8900", "", true)]
        [DataRow("100.64.0.7:8900", "", true)]
        [DataRow("[::1]:8900", "", true)]
        [DataRow("My.Name.example", " my.name.example ", true)]
        [DataRow("my.name.example:8900", "my.name.example", true)]
        [DataRow("example.com:8900", "", false)]
        [DataRow("other.example", "my.name.example", false)]
        [DataRow("localhost.example.com", "", false)]
        [DataRow("127.0.0.1.example.com", "", false)]
        [DataRow("example.com@127.0.0.1", "", false)]
        [DataRow("127.0.0.1/example.com", "", false)]
        [DataRow("", "", false)]
        [DataRow(null, "", false)]
        public void OnlyAddressesLocalhostAndTheNameInTheSettings(string host, string publicName, bool ours) =>
            Assert.AreEqual(ours, HostNameHandler.IsOurs(host, publicName));
    }
}
