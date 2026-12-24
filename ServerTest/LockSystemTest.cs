using LmpCommon.Locks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Command.Command;
using Server.System;
using System;
using System.Linq;

namespace ServerTest
{
    [TestClass]
    public class LockSystemTest
    {
        private Guid _vessel1 = Guid.NewGuid();
        private Guid _vessel2 = Guid.NewGuid();
        private string _player1 = "Player1";
        private string _player2 = "Player2";

        [TestInitialize, TestCleanup]
        public void Setup()
        {
            var allLocks = LockSystem.LockQuery.GetAllLocks().ToList();
            foreach (var l in allLocks)
            {
                LockSystem.ReleaseLock(l);
            }
        }

        [TestMethod]
        public void TestAcquireAndReleaseLock()
        {
            var lockDef = new LockDefinition(LockType.Control, _player1, _vessel1);

            // Acquire
            bool repeated;
            Assert.IsTrue(LockSystem.AcquireLock(lockDef, false, out repeated));
            Assert.IsFalse(repeated);
            Assert.IsTrue(LockSystem.LockQuery.LockBelongsToPlayer(LockType.Control, _vessel1, null, _player1));

            // Release
            Assert.IsTrue(LockSystem.ReleaseLock(lockDef));
            Assert.IsFalse(LockSystem.LockQuery.LockExists(LockType.Control, _vessel1, null));
        }

        [TestMethod]
        public void TestCannotAcquireAlreadyOwnedLock()
        {
            var lockDef1 = new LockDefinition(LockType.Control, _player1, _vessel1);
            var lockDef2 = new LockDefinition(LockType.Control, _player2, _vessel1);

            bool repeated;
            Assert.IsTrue(LockSystem.AcquireLock(lockDef1, false, out repeated));
            
            // Player2 tries to take it
            Assert.IsFalse(LockSystem.AcquireLock(lockDef2, false, out repeated));
            Assert.IsTrue(LockSystem.LockQuery.LockBelongsToPlayer(LockType.Control, _vessel1, null, _player1));
        }

        [TestMethod]
        public void TestForceAcquireLock()
        {
            var lockDef1 = new LockDefinition(LockType.Control, _player1, _vessel1);
            var lockDef2 = new LockDefinition(LockType.Control, _player2, _vessel1);

            bool repeated;
            LockSystem.AcquireLock(lockDef1, false, out repeated);
            
            // Player2 forces it
            Assert.IsTrue(LockSystem.AcquireLock(lockDef2, true, out repeated));
            Assert.IsTrue(LockSystem.LockQuery.LockBelongsToPlayer(LockType.Control, _vessel1, null, _player2));
        }

        [TestMethod]
        public void TestOnlyOneControlLockPerPlayer()
        {
            var lockDef1 = new LockDefinition(LockType.Control, _player1, _vessel1);
            var lockDef2 = new LockDefinition(LockType.Control, _player1, _vessel2);

            bool repeated;
            LockSystem.AcquireLock(lockDef1, false, out repeated);
            Assert.IsTrue(LockSystem.LockQuery.LockExists(LockType.Control, _vessel1, null));

            // Acquire second control lock, first should be released
            LockSystem.AcquireLock(lockDef2, false, out repeated);
            
            Assert.IsFalse(LockSystem.LockQuery.LockExists(LockType.Control, _vessel1, null));
            Assert.IsTrue(LockSystem.LockQuery.LockExists(LockType.Control, _vessel2, null));
        }

        /// <summary>
        /// A kerbal goes outside, and the game of the pilot asks for the new vessel while the locks of the other player are on the way.
        /// </summary>
        [TestMethod]
        public void TestWhoFliesAVesselAlsoUpdatesIt()
        {
            foreach (var type in new[] { LockType.UnloadedUpdate, LockType.Control })
                Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(type, _player1, _vessel1), false, out _));
            Assert.IsFalse(LockSystem.AcquireLock(new LockDefinition(LockType.Update, _player2, _vessel1), false, out _));
            Assert.IsFalse(LockSystem.AcquireLock(new LockDefinition(LockType.UnloadedUpdate, _player2, _vessel1), true, out _));
            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.Update, _player1, _vessel1), true, out _));

            LockSystem.ReleaseLock(new LockDefinition(LockType.Control, _player1, _vessel1));
            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.UnloadedUpdate, _player2, _vessel1), true, out _));
        }

        /// <summary>
        /// /listlocks does not know a type of lock that somebody adds and forgets here.
        /// </summary>
        [TestMethod]
        public void TestEveryLockTypeCanBeListed()
        {
            foreach (LockType type in Enum.GetValues(typeof(LockType)))
            {
                LockSystem.AcquireLock(type == LockType.Kerbal || type == LockType.Avatar ? new LockDefinition(type, _player1, "Jeb")
                    : type == LockType.Control || type == LockType.Update || type == LockType.UnloadedUpdate || type == LockType.Engineer || type == LockType.Navigator
                        ? new LockDefinition(type, _player1, _vessel1)
                    : new LockDefinition(type, _player1), true, out _);
            }

            Assert.AreEqual(Enum.GetValues(typeof(LockType)).Length, LockSystem.LockQuery.GetAllLocks().Count());
            Assert.IsTrue(new ListLocksCommand().Execute(string.Empty));
        }

        /// <summary>
        /// Two players who go for a walk at the same moment ask for the same kerbal. Only who takes over its vessel gets it from another player.
        /// </summary>
        [TestMethod]
        public void TestTheFirstPlayerWhoAsksGetsTheKerbal()
        {
            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.Kerbal, _player1, "Jeb"), false, out _));
            Assert.IsFalse(LockSystem.AcquireLock(new LockDefinition(LockType.Kerbal, _player2, "Jeb"), false, out _));
            Assert.AreEqual(_player1, LockSystem.LockQuery.GetKerbalLockOwner("Jeb"));
            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.Kerbal, _player2, "Bill"), false, out _));

            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.Kerbal, _player2, "Jeb"), true, out _));
            Assert.AreEqual(_player2, LockSystem.LockQuery.GetKerbalLockOwner("Jeb"));
        }

        /// <summary>
        /// Two players must never be the same kerbal, and a player who takes another kerbal leaves the old one to others.
        /// </summary>
        [TestMethod]
        public void TestAvatarIsOnePlayerPerKerbalAndOneKerbalPerPlayer()
        {
            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.Avatar, _player1, "Jeb"), false, out _));
            Assert.IsFalse(LockSystem.AcquireLock(new LockDefinition(LockType.Avatar, _player2, "Jeb"), false, out _));
            Assert.AreEqual(_player1, LockSystem.LockQuery.GetAvatarPlayer("Jeb"));

            Assert.IsTrue(LockSystem.AcquireLock(new LockDefinition(LockType.Avatar, _player1, "Bill"), false, out _));
            Assert.IsNull(LockSystem.LockQuery.GetAvatarPlayer("Jeb"));
            Assert.AreEqual("Bill", LockSystem.LockQuery.GetAvatarKerbal(_player1));
            Assert.AreEqual(1, LockSystem.LockQuery.GetAllPlayerLocks(_player1).Count());

            Assert.IsTrue(LockSystem.ReleaseLock(new LockDefinition(LockType.Avatar, _player1, "Bill")));
            Assert.AreEqual(0, LockSystem.LockQuery.GetAllLocks().Count());
        }
    }
}
