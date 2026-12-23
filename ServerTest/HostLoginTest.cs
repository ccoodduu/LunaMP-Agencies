using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Web;
using System;
using System.Net;

namespace ServerTest
{
    /// <summary>
    /// Who gets into the website as the host, and how often somebody may guess.
    /// </summary>
    [TestClass]
    public class HostLoginTest
    {
        private const string Password = "a good password";
        private static readonly IPAddress Home = IPAddress.Parse("192.0.2.1");

        private DateTime _now = new DateTime(2026, 1, 1);
        private string _password = Password;
        private HostLogin _login;

        [TestInitialize]
        public void Setup() => _login = new HostLogin(() => _password, () => _now);

        private LoginResult Try(string password, IPAddress address = null) => _login.TryLogin(address ?? Home, password, out _);

        [TestMethod]
        public void TheRightPasswordGivesASessionThatEnds()
        {
            Assert.AreEqual(LoginResult.Ok, _login.TryLogin(Home, Password, out var session));
            Assert.IsTrue(_login.IsLoggedIn(session));
            Assert.IsFalse(_login.IsLoggedIn(session.ToLowerInvariant()));
            _now += HostLogin.SessionTime;
            Assert.IsFalse(_login.IsLoggedIn(session));
        }

        [TestMethod]
        public void WithoutAPasswordOrWithAShortOneNobodyGetsIn()
        {
            foreach (var password in new[] { null, "", "1234567" })
            {
                _password = password;
                Assert.AreEqual(LoginResult.NoPasswordSet, Try(password));
            }
            Assert.IsFalse(_login.IsLoggedIn(null));
            Assert.IsFalse(_login.IsLoggedIn(""));
        }

        [TestMethod]
        public void OneAddressHasToWaitAfterAFewWrongPasswords()
        {
            for (var i = 0; i < HostLogin.TriesPerAddress; i++) Assert.AreEqual(LoginResult.WrongPassword, Try("wrong"));
            Assert.AreEqual(LoginResult.TooManyTries, Try(Password));
            Assert.AreEqual(LoginResult.TooManyTries, Try(Password, IPAddress.Parse("::ffff:192.0.2.1")), "the same address in another form");
            Assert.AreEqual(LoginResult.Ok, Try(Password, IPAddress.Parse("192.0.2.2")));
            _now += HostLogin.TryWindow;
            Assert.AreEqual(LoginResult.Ok, Try(Password));
        }

        [TestMethod]
        public void SomebodyAtTheSameAddressCannotShutOutAKnownHost()
        {
            for (var i = 0; i < HostLogin.TriesPerAddress; i++) _login.Check(Home, "wrong");
            Assert.AreEqual(LoginResult.TooManyTries, _login.Check(Home, Password));
            Assert.AreEqual(LoginResult.Ok, _login.Check(Home, Password, knownHost: true));
            Assert.AreEqual(LoginResult.WrongPassword, _login.Check(Home, "wrong", knownHost: true));
        }

        [TestMethod]
        public void ManyAddressesTogetherHaveALimitToo()
        {
            for (var i = 0; i < HostLogin.TriesTogether; i++) Assert.AreEqual(LoginResult.WrongPassword, Try("wrong", IPAddress.Parse($"198.51.100.{i}")));
            Assert.AreEqual(LoginResult.TooManyTries, Try("wrong", Home));
        }

        [TestMethod]
        public void AllAddressesOfOneIPv6NetworkCountAsOne()
        {
            for (var i = 0; i < HostLogin.TriesPerAddress; i++) Assert.AreEqual(LoginResult.WrongPassword, Try("wrong", IPAddress.Parse($"2001:db8:0:1::{i + 1}")));
            Assert.AreEqual(LoginResult.TooManyTries, Try(Password, IPAddress.Parse("2001:db8:0:1:ffff::1")));
            Assert.AreEqual(LoginResult.Ok, Try(Password, IPAddress.Parse("2001:db8:0:2::1")));
        }
    }
}
