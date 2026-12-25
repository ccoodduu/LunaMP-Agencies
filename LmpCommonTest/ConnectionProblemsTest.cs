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
        [DataRow(ConnectionProblems.Kicked, ConnectionProblem.Kicked, "")]
        [DataRow(ConnectionProblems.KickedAndBanned + "too loud, twice", ConnectionProblem.Banned, "too loud, twice")]
        [DataRow(ConnectionProblems.ServerRestarts, ConnectionProblem.ServerRestarts, "")]
        [DataRow(ConnectionProblems.OtherMods, ConnectionProblem.OtherMods, "")]
        [DataRow("You joined 'Bob's rockets'. Reconnecting to load its career state.", ConnectionProblem.AgencyJoined, "Bob's rockets")]
        [DataRow("Created agency 'Together'. Reconnecting to load its career state.", ConnectionProblem.AgencyJoined, "Together")]
        [DataRow("An admin moved you to 'Together'. Reconnecting to load its career state.", ConnectionProblem.MovedToAgency, "Together")]
        [DataRow("You left 'Together'. Reconnecting to your solo agency.", ConnectionProblem.AgencyLeft, "Together")]
        [DataRow("You were kicked from 'Together'. Reconnecting to your solo agency.", ConnectionProblem.AgencyKickedYou, "Together")]
        [DataRow("'Together' was dissolved. Reconnecting to your own agency.", ConnectionProblem.AgencyDissolved, "Together")]
        [DataRow("You left '", ConnectionProblem.Other, "")]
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
