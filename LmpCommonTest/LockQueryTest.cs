using LmpCommon.Locks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    [TestClass]
    public class LockQueryTest
    {
        /// <summary>
        /// A kerbal goes outside. Its player gets the update lock, and another game that just loaded the kerbal the one for unloaded vessels.
        /// </summary>
        [TestMethod]
        public void WhoHasTheUpdateLockUpdatesTheVessel()
        {
            var store = new LockStore();
            var query = new LockQuery(store);
            var kerbal = Guid.NewGuid();
            store.AddOrUpdateLock(new LockDefinition(LockType.UnloadedUpdate, "Watcher", kerbal));
            Assert.IsTrue(query.PlayerUpdatesVessel(kerbal, "Watcher"), "nobody else does");

            store.AddOrUpdateLock(new LockDefinition(LockType.Update, "Owner", kerbal));
            Assert.IsTrue(query.PlayerUpdatesVessel(kerbal, "Owner"));
            Assert.IsFalse(query.PlayerUpdatesVessel(kerbal, "Watcher"), "would drop everything about the kerbal");
        }

        /// <summary>
        /// The controls go over before the update lock does, and the times of the new pilot do not fit to the game of the other one.
        /// </summary>
        [TestMethod]
        public void ThePilotTellsWhereTheVesselIs()
        {
            var store = new LockStore();
            var query = new LockQuery(store);
            var craft = Guid.NewGuid();
            Assert.IsNull(query.GetPositionSender(craft));

            store.AddOrUpdateLock(new LockDefinition(LockType.Update, "Before", craft));
            Assert.AreEqual("Before", query.GetPositionSender(craft));
            store.AddOrUpdateLock(new LockDefinition(LockType.Control, "Pilot", craft));
            Assert.AreEqual("Pilot", query.GetPositionSender(craft));
        }
    }
}
