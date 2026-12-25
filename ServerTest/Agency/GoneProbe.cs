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
    /// PROBE A kerbal gets up from the seat of a rover and sits down again at once. The server stores vessels beside the thread that receives, so
    /// the first definition of the kerbal can still wait when the coupling comes. It can also come after the coupling.
    /// </summary>
    [TestClass, DoNotParallelize]
    public class GoneProbe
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


        private static void CoupleAs(ClientStructure client, Guid dominant, uint dominantPart, Guid weak, uint weakPart)
        {
            var data = Factory.CreateNewMessageData<VesselCoupleMsgData>();
            data.VesselId = dominant; data.PartFlightId = dominantPart; data.CoupledVesselId = weak; data.CoupledPartFlightId = weakPart;
            Send(client, data);
        }

        private static string Parts(Guid id) => VesselStoreSystem.CurrentVessels.TryGetValue(id, out var v) ? string.Join(",", AgencyVesselMap.PartIds(v)) : "-";
        private static string Has(ClientStructure c, params (string, Guid)[] names) => string.Join(" | ", c.SendMessageQueue.Select(m => m.Data).Select(d =>
            d is VesselProtoMsgData p ? $"proto {names.First(n => n.Item2 == p.VesselId).Item1} [{string.Join(",", AgencyVesselMap.PartIds(new Server.System.Vessel.Classes.Vessel(Encoding.UTF8.GetString(p.Data, 0, p.NumBytes))))}] pid={(Encoding.UTF8.GetString(p.Data, 0, p.NumBytes).Contains(p.VesselId.ToString("N")) ? "ok" : "WRONG")}" :
            d is VesselRemoveMsgData r ? $"remove {names.FirstOrDefault(n => n.Item2 == r.VesselId).Item1}" :
            d is VesselCoupleMsgData ? "couple" : d is LockAcquireMsgData l ? "lock " + l.Lock.PlayerName : null).Where(x => x != null));

        public TestContext TestContext { get; set; }
        private void Say(string s) => TestContext.WriteLine(s);
        private void AddClients() { Server.Context.ServerContext.ServerRunning = true; foreach (var c in new[] { _pilot, _watcher }) Server.Context.ServerContext.Clients.TryAdd(c.Endpoint, c); }

        /// P1: seated before (stored rover has the kerbal), gets up; rover without the kerbal and the kerbal wait in the queue; sits down; pilot gone
        [TestMethod]
        public void P1_SeatedBefore_PilotGone()
        {
            AddClients();
            Define(_pilot, _rover, Rover, Kerbal); VesselDataUpdater.WaitForChanges(_rover);
            var second = Guid.NewGuid();
            Undock(second);
            lock (AgencyVesselMap.TransactionGate)
            {
                Define(_pilot, second, Kerbal);
                Define(_pilot, _rover, Rover);
                CoupleAs(_pilot, _rover, Rover, second, Kerbal);
                VesselRemovalTest.RemoveAsClient(_pilot, second, false);
            }
            VesselDataUpdater.WaitForChanges(_rover); VesselDataUpdater.WaitForChanges(second);
            Server.Context.ServerContext.Clients.TryRemove(_pilot.Endpoint, out _);
            System.Threading.Thread.Sleep(5000);
            Say($"P1 rover [{Parts(_rover)}] kerbal [{Parts(second)}]");
        }

        /// P2: docked, >10 s, undocked under a new id, then the other game's late message about the first docking
        [TestMethod]
        public void P2_LateSecondCouple()
        {
            AddClients();
            Define(_pilot, _kerbal, Kerbal); VesselDataUpdater.WaitForChanges(_kerbal);
            Couple(_pilot); Define(_pilot, _rover, Rover, Kerbal); VesselDataUpdater.WaitForChanges(_rover);
            System.Threading.Thread.Sleep(10500);
            var piece = Guid.NewGuid();
            Undock(piece); Define(_pilot, piece, Kerbal); Define(_pilot, _rover, Rover);
            VesselDataUpdater.WaitForChanges(_rover); VesselDataUpdater.WaitForChanges(piece);
            Couple(_watcher);
            Say($"P2 waiting={CouplingSystem.IsWaiting(_kerbal)}");
            VesselRemovalTest.Drain(_pilot); VesselRemovalTest.Drain(_watcher);
            Define(_pilot, piece, Kerbal); VesselDataUpdater.WaitForChanges(piece);
            Define(_pilot, _rover, Rover); VesselDataUpdater.WaitForChanges(_rover);
            Say($"P2 pilot gets: {Has(_pilot, ("rover", _rover), ("piece", piece), ("old", _kerbal))}");
            Say($"P2 watcher gets: {Has(_watcher, ("rover", _rover), ("piece", piece), ("old", _kerbal))}");
            Say($"P2 store rover [{Parts(_rover)}] piece [{Parts(piece)}] old [{Parts(_kerbal)}]");
        }

        /// P3: the games disagree which vessel is the dominant one
        [TestMethod]
        public void P3_ReversedSecondCouple()
        {
            AddClients();
            Define(_watcher, _kerbal, Kerbal); VesselDataUpdater.WaitForChanges(_kerbal);
            Couple(_pilot); Define(_pilot, _rover, Rover, Kerbal); VesselDataUpdater.WaitForChanges(_rover);
            CoupleAs(_watcher, _kerbal, Kerbal, _rover, Rover);
            Say($"P3 rover waiting={CouplingSystem.IsWaiting(_rover)}");
            VesselRemovalTest.Drain(_watcher);
            Define(_pilot, _rover, Rover, Kerbal, 7u); VesselDataUpdater.WaitForChanges(_rover);
            Say($"P3 store rover [{Parts(_rover)}] watcher gets: {Has(_watcher, ("rover", _rover), ("old", _kerbal))}");
            VesselRemovalTest.Drain(_watcher);
            Send(_watcher, Factory.CreateNewMessageData<VesselSyncMsgData>());
            Say($"P3 who joins gets: {Has(_watcher, ("rover", _rover), ("old", _kerbal))}");
        }

        /// P4: coupled, then both are destroyed before the merged vessel was sent
        [TestMethod]
        public void P4_BothDestroyed()
        {
            AddClients();
            Define(_pilot, _kerbal, Kerbal); VesselDataUpdater.WaitForChanges(_kerbal);
            Couple(_pilot);
            VesselRemovalTest.RemoveAsClient(_pilot, _kerbal, false);
            VesselRemovalTest.RemoveAsClient(_pilot, _rover, false);
            VesselRemovalTest.Drain(_watcher);
            System.Threading.Thread.Sleep(62000);
            Say($"P4 store rover [{Parts(_rover)}] kerbal [{Parts(_kerbal)}] watcher gets: {Has(_watcher, ("rover", _rover), ("kerbal", _kerbal))}");
        }

        /// P5: parent's definition without the kerbal comes after the coupling
        [TestMethod]
        public void P5_ParentAfterCouple()
        {
            AddClients();
            Define(_pilot, _rover, Rover, Kerbal, 7u); VesselDataUpdater.WaitForChanges(_rover);
            var second = Guid.NewGuid();
            lock (AgencyVesselMap.TransactionGate)
            {
                Undock(second);
                VesselRemovalTest.Drain(_pilot);
                CoupleAs(_pilot, _rover, Rover, second, Kerbal);
                Define(_pilot, second, Kerbal);
                Define(_pilot, _rover, Rover);
                VesselRemovalTest.RemoveAsClient(_pilot, second, false);
            }
            VesselDataUpdater.WaitForChanges(_rover); VesselDataUpdater.WaitForChanges(second);
            Say($"P5 pilot gets: {Has(_pilot, ("rover", _rover), ("second", second))}; store rover [{Parts(_rover)}] second [{Parts(second)}]");
        }

        /// P6: who asks for a lock of a vessel that is gone hears nothing
        [TestMethod]
        public void P6_LockAnswer()
        {
            AddClients();
            Define(_pilot, _kerbal, Kerbal); VesselDataUpdater.WaitForChanges(_kerbal);
            VesselRemovalTest.RemoveAsClient(_pilot, _kerbal, true);
            VesselRemovalTest.Drain(_watcher);
            var data = Factory.CreateNewMessageData<LockAcquireMsgData>();
            data.Lock = new LockDefinition(LockType.Control, _watcher.PlayerName, _kerbal);
            new LockSystemMsgReader().HandleMessage(_watcher, Factory.CreateNew<LockCliMsg>(data));
            Say($"P6 watcher gets {_watcher.SendMessageQueue.Count} messages: {Has(_watcher)}; has lock={LockSystem.LockQuery.ControlLockBelongsToPlayer(_kerbal, _watcher.PlayerName)}");
        }

        /// P7: agency record of a vessel that was defined after the coupling and is given back
        [TestMethod]
        public void P7_OwnerOfRestored()
        {
            AddClients();
            SitDownAtOnce(true);
            Server.Context.ServerContext.Clients.TryRemove(_pilot.Endpoint, out _);
            System.Threading.Thread.Sleep(5000);
            Say($"P7 store kerbal [{Parts(_kerbal)}] waiting={CouplingSystem.IsWaiting(_kerbal)} owner={AgencyVesselMap.Get(_kerbal)?.OwnerAgencyId} rover owner={AgencyVesselMap.Get(_rover)?.OwnerAgencyId} watcher: {Has(_watcher, ("rover", _rover), ("kerbal", _kerbal))}");
        }

        /// P5b: as P5, but the kerbal is stored already when the coupling comes
        [TestMethod]
        public void P5b_ParentAfterCouple_KerbalStored()
        {
            AddClients();
            Define(_pilot, _rover, Rover, Kerbal, 7u); VesselDataUpdater.WaitForChanges(_rover);
            var second = Guid.NewGuid();
            Undock(second); Define(_pilot, second, Kerbal); VesselDataUpdater.WaitForChanges(second);
            VesselRemovalTest.Drain(_pilot);
            CoupleAs(_pilot, _rover, Rover, second, Kerbal);
            Define(_pilot, _rover, Rover);
            VesselRemovalTest.RemoveAsClient(_pilot, second, false);
            VesselDataUpdater.WaitForChanges(_rover); VesselDataUpdater.WaitForChanges(second);
            Say($"P5b pilot gets: {Has(_pilot, ("rover", _rover), ("second", second))}; store rover [{Parts(_rover)}] second [{Parts(second)}]");
        }

        /// P1b: as P1, but the kerbal is stored already
        [TestMethod]
        public void P1b_KerbalStored_PilotGone()
        {
            AddClients();
            Define(_pilot, _rover, Rover, Kerbal); VesselDataUpdater.WaitForChanges(_rover);
            var second = Guid.NewGuid();
            Undock(second); Define(_pilot, second, Kerbal); VesselDataUpdater.WaitForChanges(second);
            lock (AgencyVesselMap.TransactionGate)
            {
                Define(_pilot, _rover, Rover);
                CoupleAs(_pilot, _rover, Rover, second, Kerbal);
                VesselRemovalTest.RemoveAsClient(_pilot, second, false);
            }
            VesselDataUpdater.WaitForChanges(_rover); VesselDataUpdater.WaitForChanges(second);
            Say($"P1b rover [{Parts(_rover)}] kerbal [{Parts(second)}]");
        }

        /// P10: the kerbal moves at once from the seat of one rover to that of another; the first rover's old copy comes late
        [TestMethod]
        public void P10_OtherRover()
        {
            AddClients();
            var other = Guid.NewGuid();
            Define(_pilot, _rover, Rover, Kerbal); Define(_pilot, other, 5001u); VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
            var second = Guid.NewGuid();
            Undock(second); Define(_pilot, second, Kerbal); 
            CoupleAs(_pilot, other, 5001u, second, Kerbal);
            VesselRemovalTest.RemoveAsClient(_pilot, second, false);
            VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
            Say($"P10 before merged: first [{Parts(_rover)}] other [{Parts(other)}] kerbal [{Parts(second)}] waiting {CouplingSystem.IsWaiting(second)}");
            Define(_watcher, _rover, Rover, Kerbal, 7u); VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
            VesselRemovalTest.Drain(_pilot);
            Define(_pilot, other, 5001u); VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
            Say($"P10 after late copy: first [{Parts(_rover)}] other [{Parts(other)}] kerbal [{Parts(second)}] waiting {CouplingSystem.IsWaiting(second)} pilot gets {Has(_pilot, ("first", _rover), ("other", other), ("kerbal", second))}");
        }

        /// P11: random order with late copies and second messages of the other game: the kerbal is in one place in the end
        [TestMethod]
        public void P11_Random()
        {
            AddClients();
            var wrong = 0;
            for (var seed = 0; seed < 400; seed++)
            {
                var random = new Random(seed);
                Guid rover = Guid.NewGuid(), kerbal = Guid.NewGuid();
                Define(_pilot, rover, Rover); Define(_pilot, kerbal, Kerbal);
                var all = new global::System.Collections.Generic.List<Guid> { kerbal };
                var sits = false;
                for (var i = random.Next(1, 7); i > 0; i--)
                {
                    if (!sits)
                    {
                        CoupleAs(_pilot, rover, Rover, kerbal, Kerbal);
                        VesselRemovalTest.RemoveAsClient(_pilot, kerbal, false);
                        if (random.Next(2) == 0) CoupleAs(_watcher, rover, Rover, kerbal, Kerbal);
                        if (random.Next(2) == 0) Define(_watcher, kerbal, Kerbal);
                        Define(_pilot, rover, Rover, Kerbal);
                        if (random.Next(2) == 0) CoupleAs(_watcher, rover, Rover, kerbal, Kerbal);
                        if (random.Next(2) == 0) Lock(_watcher, kerbal);
                    }
                    else
                    {
                        kerbal = Guid.NewGuid(); all.Add(kerbal);
                        UndockFrom(rover, kerbal); Define(_pilot, kerbal, Kerbal);
                        if (random.Next(2) == 0) Define(_watcher, all[random.Next(all.Count - 1)], Kerbal);
                        Define(_pilot, rover, Rover);
                    }
                    sits = !sits;
                    if (random.Next(3) == 0) VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
                }
                VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
                var there = all.Where(VesselStoreSystem.VesselExists).ToArray();
                var ok = sits ? there.Length == 0 && Parts(rover) == "1001,2001" : there.Length == 1 && there[0] == kerbal && Parts(rover) == "1001";
                if (!ok && wrong++ < 5) Say($"P11 seed {seed}: sits={sits} rover [{Parts(rover)}] there {there.Length} of {all.Count}, last there={VesselStoreSystem.VesselExists(kerbal)} waiting={all.Count(CouplingSystem.IsWaiting)}");
            }
            Say($"P11 wrong {wrong} of 400");
        }

        /// P3b: both games send the coupling at the same time, each with its own dominant vessel, then both send their merged vessel
        [TestMethod]
        public void P3b_BothDominant()
        {
            AddClients();
            Define(_watcher, _kerbal, Kerbal); VesselDataUpdater.WaitForChanges(_kerbal);
            Couple(_pilot);
            CoupleAs(_watcher, _kerbal, Kerbal, _rover, Rover);
            Define(_pilot, _rover, Rover, Kerbal); Define(_watcher, _kerbal, Kerbal, Rover);
            VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(5));
            Say($"P3b store rover [{Parts(_rover)}] other [{Parts(_kerbal)}]");
            VesselRemovalTest.Drain(_watcher);
            Send(_watcher, Factory.CreateNewMessageData<VesselSyncMsgData>());
            Say($"P3b who joins gets: '{Has(_watcher, ("rover", _rover), ("other", _kerbal))}'");
            VesselRemovalTest.Drain(_watcher);
            System.Threading.Thread.Sleep(62000);
            Say($"P3b after a minute store rover [{Parts(_rover)}] other [{Parts(_kerbal)}] watcher gets: {Has(_watcher, ("rover", _rover), ("other", _kerbal))}");
        }

        /// P12: leftovers in the lists
        [TestMethod]
        public void P12_Leftovers()
        {
            AddClients();
            P8_UpAndDownOften();
            System.Threading.Thread.Sleep(10500);
            foreach (var (type, name) in new[] { (typeof(CouplingSystem), "Open"), (typeof(CouplingSystem), "Recent"), (typeof(CouplingSystem), "SplitOff"), (typeof(VesselDataUpdater), "RemovedAfter") })
            {
                var d = (global::System.Collections.ICollection)type.GetField(name, global::System.Reflection.BindingFlags.NonPublic | global::System.Reflection.BindingFlags.Static).GetValue(null);
                Say($"P12 {name}: {d.Count}");
            }
        }

        /// P8: three times up and down in one go, with a new id each time, and then the merged one
        [TestMethod]
        public void P8_UpAndDownOften()
        {
            AddClients();
            Define(_pilot, _rover, Rover, Kerbal); VesselDataUpdater.WaitForChanges(_rover);
            var ids = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid()).ToArray();
            var random = new Random(1);
            foreach (var id in ids)
            {
                Undock(id);
                Define(_pilot, id, Kerbal);
                if (random.Next(2) == 0) Define(_pilot, _rover, Rover);
                if (random.Next(3) == 0) System.Threading.Thread.Sleep(1);
                CoupleAs(_pilot, _rover, Rover, id, Kerbal);
                VesselRemovalTest.RemoveAsClient(_pilot, id, false);
                if (random.Next(2) == 0) Define(_pilot, _rover, Rover, Kerbal);
            }
            Define(_pilot, _rover, Rover, Kerbal);
            VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(10));
            System.Threading.Thread.Sleep(500);
            Say($"P8 rover [{Parts(_rover)}] kerbals left {ids.Count(VesselStoreSystem.VesselExists)} waiting {ids.Count(CouplingSystem.IsWaiting)}");
            var last = Guid.NewGuid(); Undock(last); Define(_pilot, last, Kerbal); Define(_pilot, _rover, Rover);
            VesselDataUpdater.WaitForChanges(TimeSpan.FromSeconds(10));
            Say($"P8 after last undock rover [{Parts(_rover)}] kerbal [{Parts(last)}]");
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

        private void Undock(Guid newVessel) => UndockFrom(_rover, newVessel);
        private void UndockFrom(Guid from, Guid newVessel)
        {
            var data = Factory.CreateNewMessageData<VesselUndockMsgData>();
            data.VesselId = from;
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
