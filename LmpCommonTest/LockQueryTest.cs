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
    }
}
