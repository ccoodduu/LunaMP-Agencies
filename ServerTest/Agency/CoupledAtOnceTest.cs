using LmpCommon.Locks;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Data.Vessel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Client;
using Server.Message;
using Server.Settings.Structures;
using Server.System;
using Server.System.Vessel;
using System;
using System.Linq;
using System.Text;

namespace ServerTest.Agency
{
    /// <summary>
    /// A kerbal gets up from the seat of a rover and sits down again at once. The server stores vessels beside the thread that receives, so
    /// the first definition of the kerbal can still wait when the coupling comes. It can also come after the coupling.
    /// </summary>
    [TestClass, DoNotParallelize]
    public class CoupledAtOnceTest
    {
        private const uint Rover = 1001, Kerbal = 2001;
        private static readonly ClientMessageFactory Factory = new ClientMessageFactory();
        private readonly Guid _rover = Guid.NewGuid(), _kerbal = Guid.NewGuid();
        private AgencyEconomyTest.Fixture _fixture;
        private VesselRemovalTest.StockMode _stockMode;
        private ClientStructure _pilot, _watcher;
        private bool _modControl;

        [TestInitialize]
        public void Setup()
        {
            _modControl = GeneralSettings.SettingsStore.ModControl;
            GeneralSettings.SettingsStore.ModControl = false;
            _fixture = new AgencyEconomyTest.Fixture();
            _stockMode = new VesselRemovalTest.StockMode();
            _pilot = _fixture.Client;
            _watcher = EvaRegistrationTest.Clone(_fixture, "watcher", 0);
            Define(_pilot, _rover, Rover);
            VesselDataUpdater.WaitForChanges(_rover);
            VesselRemovalTest.Drain(_watcher);
        }

        [TestCleanup]
        public void Cleanup()
        {
            LockSystem.ReleasePlayerLocks(_watcher);
            _stockMode.Dispose();
            _fixture.Dispose();
            GeneralSettings.SettingsStore.ModControl = _modControl;
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void TheKerbalIsOnlyInTheSeat(bool isDefinedAfterTheCoupling)
        {
            SitDownAtOnce(isDefinedAfterTheCoupling);
            Assert.IsTrue(VesselStoreSystem.VesselExists(_kerbal), "The game of the pilot can still crash. Then the kerbal has to be somewhere.");
            VesselRemovalTest.Drain(_watcher);
            Send(_watcher, Factory.CreateNewMessageData<VesselSyncMsgData>());
            Assert.AreEqual(_rover, VesselRemovalTest.Received<VesselProtoMsgData>(_watcher).Single().VesselId);

            Define(_pilot, _rover, Rover, Kerbal);
            VesselDataUpdater.WaitForChanges(_rover);
            Assert.IsFalse(VesselStoreSystem.VesselExists(_kerbal));
            Assert.AreEqual(_kerbal, VesselRemovalTest.Received<VesselRemoveMsgData>(_watcher).Single().VesselId);
        }

        [TestMethod]
        public void TheOthersDoNotGetADefinitionThatComesAfterTheCoupling()
        {
            SitDownAtOnce(true);
            Assert.AreEqual(0, VesselRemovalTest.Received<VesselProtoMsgData>(_watcher).Length);
        }

        [TestMethod]
        public void NobodyGetsTheLocksOfTheKerbalInTheSeat()
        {
            SitDownAtOnce(false);
            Lock(_watcher, _kerbal);
            Define(_pilot, _rover, Rover, Kerbal);
            VesselDataUpdater.WaitForChanges(_rover);
            Assert.IsFalse(LockSystem.LockQuery.UpdateLockExists(_kerbal));

            Lock(_watcher, _kerbal);
            Assert.IsFalse(LockSystem.LockQuery.UpdateLockExists(_kerbal), "This game has not heard of the coupling yet.");
        }

        /// <summary>The game of the watcher is late, and the kerbal is on the way out of the seat again.</summary>
        [TestMethod]
        public void ALateDefinitionDoesNotCountWhenTheKerbalGetsUpAgain()
        {
            SitDownAtOnce(false);
            Define(_pilot, _rover, Rover, Kerbal);
            VesselDataUpdater.WaitForChanges(_rover);
            Undock(Guid.NewGuid());
            VesselRemovalTest.Drain(_pilot);

            Define(_watcher, _kerbal, Kerbal);
            VesselDataUpdater.WaitForChanges(_kerbal);
            Assert.IsFalse(VesselStoreSystem.VesselExists(_kerbal));
            Assert.AreEqual(0, VesselRemovalTest.Received<VesselProtoMsgData>(_pilot).Length);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void AnUndockingBringsAVesselBack(bool isRightAfterTheCoupling)
        {
            SitDownAtOnce(false);
            if (isRightAfterTheCoupling) Undock(_kerbal);
            Define(_pilot, _rover, Rover, Kerbal);
            VesselDataUpdater.WaitForChanges(_rover);
            if (!isRightAfterTheCoupling) Undock(_kerbal);
            VesselRemovalTest.Drain(_watcher);

            Define(_pilot, _kerbal, Kerbal);
            VesselDataUpdater.WaitForChanges(_kerbal);
            Assert.IsTrue(VesselStoreSystem.VesselExists(_kerbal));
            Assert.AreEqual(_kerbal, VesselRemovalTest.Received<VesselProtoMsgData>(_watcher).Single().VesselId);
            Lock(_watcher, _kerbal);
            Assert.IsTrue(LockSystem.LockQuery.UpdateLockBelongsToPlayer(_kerbal, _watcher.PlayerName));
        }

        /// <summary>The other game sees the ports touch too, and is late.</summary>
        [TestMethod]
        public void ASecondMessageAboutTheSameCouplingChangesNothing()
        {
            SitDownAtOnce(false);
            Define(_pilot, _rover, Rover, Kerbal);
            VesselDataUpdater.WaitForChanges(_rover);

            Couple(_watcher);
            Assert.IsFalse(CouplingSystem.IsWaiting(_kerbal));
            Assert.IsFalse(VesselStoreSystem.VesselExists(_kerbal));
        }

        /// <summary>A kerbal who falls from the ladder is gone at once, and the own vessel of a player is not removed for good.</summary>
        [TestMethod]
        public void AVesselThatIsGoneBeforeItIsStoredStaysAway()
        {
            lock (AgencyVesselMap.TransactionGate)
            {
                Define(_pilot, _kerbal, Kerbal);
                VesselRemovalTest.RemoveAsClient(_pilot, _kerbal, false);
            }
            VesselDataUpdater.WaitForChanges(_kerbal);
            Assert.IsFalse(VesselStoreSystem.VesselExists(_kerbal));

            Define(_pilot, _kerbal, Kerbal);
            VesselDataUpdater.WaitForChanges(_kerbal);
            Assert.IsTrue(VesselStoreSystem.VesselExists(_kerbal), "Only what came before the removal is too late.");
        }

        /// <summary>Nothing is stored as long as this thread has the gate.</summary>
        private void SitDownAtOnce(bool isDefinedAfterTheCoupling)
        {
            lock (AgencyVesselMap.TransactionGate)
            {
                if (!isDefinedAfterTheCoupling) Define(_pilot, _kerbal, Kerbal);
                Couple(_pilot);
                if (isDefinedAfterTheCoupling) Define(_pilot, _kerbal, Kerbal);
                VesselRemovalTest.RemoveAsClient(_pilot, _kerbal, false);
            }
            VesselDataUpdater.WaitForChanges(_kerbal);
        }

        private static void Send(ClientStructure client, VesselBaseMsgData data) =>
            new VesselMsgReader().HandleMessage(client, Factory.CreateNew<VesselCliMsg>(data));

        private static void Define(ClientStructure client, Guid vessel, params uint[] parts)
        {
            var data = Factory.CreateNewMessageData<VesselProtoMsgData>();
            data.VesselId = vessel;
            data.Data = Encoding.UTF8.GetBytes(VesselRemovalTest.Proto(vessel, parts));
            data.NumBytes = data.Data.Length;
            Send(client, data);
        }

        private void Couple(ClientStructure client)
        {
            var data = Factory.CreateNewMessageData<VesselCoupleMsgData>();
            data.VesselId = _rover;
            data.PartFlightId = Rover;
            data.CoupledVesselId = _kerbal;
            data.CoupledPartFlightId = Kerbal;
            Send(client, data);
        }

        private void Undock(Guid newVessel)
        {
            var data = Factory.CreateNewMessageData<VesselUndockMsgData>();
            data.VesselId = _rover;
            data.PartFlightId = Kerbal;
            data.NewVesselId = newVessel;
            Send(_pilot, data);
        }

        private static void Lock(ClientStructure client, Guid vessel)
        {
            var data = Factory.CreateNewMessageData<LockAcquireMsgData>();
            data.Lock = new LockDefinition(LockType.Update, client.PlayerName, vessel);
            new LockSystemMsgReader().HandleMessage(client, Factory.CreateNew<LockCliMsg>(data));
        }
    }
}
