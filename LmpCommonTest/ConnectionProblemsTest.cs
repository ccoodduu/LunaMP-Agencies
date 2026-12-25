using LmpCommon.Connection;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class ConnectionProblemsTest
    {
        [DataTestMethod]
        [DataRow(ConnectionProblems.WrongPassword, ConnectionProblem.WrongPassword, "")]
        [DataRow(ConnectionProblems.Handshake + ConnectionProblems.ServerFull, ConnectionProblem.ServerFull, "")]
        [DataRow(ConnectionProblems.Handshake + ConnectionProblems.NameTooLong + "15", ConnectionProblem.NameTooLong, "15")]
        [DataRow(ConnectionProblems.Handshake + ConnectionProblems.NameCharacters, ConnectionProblem.NameNotAllowed, "")]
        [DataRow(ConnectionProblems.Kicked + "too loud", ConnectionProblem.Kicked, "too loud")]
        [DataRow(ConnectionProblems.TimedOut, ConnectionProblem.ConnectionLost, "")]
        [DataRow(ConnectionProblems.Quit, ConnectionProblem.None, "")]
        [DataRow("Quiet hours", ConnectionProblem.Other, "")]
        [DataRow("Your mods do not fit this server. Banned", ConnectionProblem.Other, "")]
        [DataRow("", ConnectionProblem.Other, "")]
        [DataRow(null, ConnectionProblem.Other, "")]
        public void TheReasonIsRecognized(string reason, ConnectionProblem problem, string detail)
        {
            Assert.AreEqual(problem, ConnectionProblems.Find(reason, out var found));
            Assert.AreEqual(detail, found);
        }

        [DataTestMethod]
        [DataRow("Ann", true)]
        [DataRow("Ann-2_x", true)]
        [DataRow("Søren", false)]
        [DataRow("Two words", false)]
        [DataRow("", false)]
        [DataRow(null, false)]
        public void NamesThatEveryServerTakes(string name, bool allowed) => Assert.AreEqual(allowed, ConnectionProblems.IsNameAllowed(name));
    }
}
