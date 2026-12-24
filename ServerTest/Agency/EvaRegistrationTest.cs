using Lidgren.Network;
using LmpCommon.Agency;
using LmpCommon.Locks;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Agency;
using LmpCommon.Message.Data.Vessel;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace ServerTest.Agency
{
    [TestClass, DoNotParallelize]
    public class EvaRegistrationTest
    {
        private static int _endpoint = 32500;

        private static string Tail => string.Concat(new[] { "ORBIT", "ACTIONGROUPS", "DISCOVERY", "FLIGHTPLAN", "CTRLSTATE", "VESSELMODULES" }.Select(n => n + "\n{\n}\n"));
        private static string Proto(Guid id, uint uid, params string[] crew) => "pid = " + id.ToString("N") + "\nname = Fixture\nroot = 0\nPART\n{\nname = probe\nuid = " + uid + "\n" + string.Concat(crew.Select(c => "crew = " + c + "\n")) + "}\n" + Tail;
        private static string EvaProto(Guid id, uint uid, string crew) => "type = EVA\npid = " + id.ToString("N") + "\nname = " + crew + "\nroot = 0\nPART\n{\nname = kerbalEVA\nuid = " + uid + "\ncrew = " + crew + "\n}\n" + Tail;

        private sealed class Held : IDisposable
        {
            private readonly LockDefinition _lock;
            internal Held(AgencyEconomyTest.Fixture fixture, LockType type, Guid vessel)
            {
                _lock = new LockDefinition(type, fixture.Client.PlayerName, vessel);
                Assert.IsTrue(LockSystem.AcquireLock(_lock, true, out _));
            }
            public void Dispose() => LockSystem.ReleaseLock(_lock);
        }

        private static Guid Parent(AgencyEconomyTest.Fixture fixture, uint uid, params string[] crew)
        {
            var parent = AgencyEconomyTopologyTest.Launch(fixture, uid, out _);
            VesselStoreSystem.CurrentVessels[parent] = new Server.System.Vessel.Classes.Vessel(Proto(parent, uid, crew));
            return parent;
        }

        private static Guid Craft(AgencyEconomyTest.Fixture fixture, uint uid, params string[] crew)
        {
            var id = AgencyEconomyTopologyTest.Launch(fixture, uid, out _);
            VesselStoreSystem.CurrentVessels[id] = new Server.System.Vessel.Classes.Vessel(Proto(id, uid, crew));
            return id;
        }

        internal static void SendProto(ClientStructure client, Guid id, string raw, Action<VesselProtoMsgData> tweak = null)
        {
            var factory = new ClientMessageFactory();
            var data = factory.CreateNewMessageData<VesselProtoMsgData>();
            data.VesselId = id; data.Data = Encoding.UTF8.GetBytes(raw); data.NumBytes = data.Data.Length;
            tweak?.Invoke(data);
            var modControl = GeneralSettings.SettingsStore.ModControl;
            GeneralSettings.SettingsStore.ModControl = false;
            try { new Server.Message.VesselMsgReader().HandleMessage(client, factory.CreateNew<VesselCliMsg>(data)); }
            finally { GeneralSettings.SettingsStore.ModControl = modControl; }
        }

        private static EconomyResult LastResult(ClientStructure client) => client.SendMessageQueue.Select(m => m.Data).OfType<AgencyEconomyResultMsgData>().Last().Result;

        private static EconomyResult Register(AgencyEconomyTest.Fixture fixture, Guid parent, string crew, uint uid, ClientStructure client = null)
        {
            var id = Guid.NewGuid(); var raw = EvaProto(id, uid, crew);
            var message = new ClientMessageFactory().CreateNewMessageData<VesselProtoMsgData>();
            message.VesselId = id; message.EconomyParentVesselId = parent; message.EconomyEvaCrew = crew;
            return AgencyEconomyStore.RegisterEva(client ?? fixture.Client, message, raw, new Server.System.Vessel.Classes.Vessel(raw));
        }

        // A crewless parent proto from the lock holder, which is what leaves the departure ticket behind.
        private static void Depart(AgencyEconomyTest.Fixture fixture, Guid parent, uint uid, LockType lockType = LockType.Update)
        {
            using (new Held(fixture, lockType, parent)) SendProto(fixture.Client, parent, Proto(parent, uid));
        }

        private static ToolingCargo Cargo(string crew, uint container) => new ToolingCargo { Name = "cargo", Count = 1, ContainerFlightId = container, CrewName = crew };

        // ClientStructure equality is the endpoint, so a second player needs a connection of its own.
        internal static void OwnConnection(ClientStructure client, IPEndPoint endpoint)
        {
            var connection = (NetConnection)RuntimeHelpers.GetUninitializedObject(typeof(NetConnection));
            typeof(NetConnection).GetField("m_remoteEndPoint", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(connection, endpoint);
            typeof(ClientStructure).GetField("<Connection>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(client, connection);
        }

        internal static ClientStructure Clone(AgencyEconomyTest.Fixture fixture, string uniqueId, long connectionTicks)
        {
            var clone = (ClientStructure)typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(fixture.Client, null);
            typeof(ClientStructure).GetField("<SendMessageQueue>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(clone, new ConcurrentQueue<LmpCommon.Message.Interface.IServerMessageBase>());
            typeof(ClientStructure).GetField("<ConnectionTime>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(clone, new DateTime(connectionTicks, DateTimeKind.Utc));
            clone.UniqueIdentifier = uniqueId; clone.PlayerName = "Clone" + uniqueId;
            var endpoint = new IPEndPoint(IPAddress.Loopback, ++_endpoint);
            OwnConnection(clone, endpoint);
            ServerContext.Clients[endpoint] = clone;
            var agency = AgencyStore.Agencies[fixture.Client.AgencyId];
            if (!agency.HasMember(uniqueId)) agency.Members.Add(new Server.Agency.Agency.Member { UniqueId = uniqueId, DisplayName = clone.PlayerName });
            return clone;
        }

        [TestMethod]
        public void CrewlessParentArrivingFirstStillLetsTheEvaRegisterAndMovesItsCargo()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2001, "Bob");
                Assert.IsTrue(AgencyEconomyStore.UpdateCargoBindings(parent, new uint[] { 2001 }, new[] { Cargo("Bob", 2001) }));
                Depart(fixture, parent, 2001);
                Assert.IsTrue(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
                CollectionAssert.AreEqual(new string[0], VesselStoreSystem.CurrentVessels[parent].Parts.GetAllValues().SelectMany(p => p.Fields.GetAll()).Where(f => f.Key == "crew").Select(f => f.Value).ToArray());
                var eva = Guid.NewGuid();
                SendProto(fixture.Client, eva, EvaProto(eva, 2002, "Bob"), m => { m.EconomyParentVesselId = parent; m.EconomyEvaCrew = "Bob"; });
                var result = LastResult(fixture.Client);
                Assert.IsTrue(result.Success, result.Reason);
                Assert.AreEqual(eva, result.RequestId, "RegisterEva results must not carry an empty request id.");
                Assert.AreEqual(eva, result.VesselId);
                Assert.IsTrue(VesselStoreSystem.VesselExists(eva));
                Assert.AreEqual(fixture.Client.AgencyId, AgencyVesselMap.Get(eva).OwnerAgencyId);
                Assert.AreEqual(0, fixture.Snapshot.Vessels.Single(v => v.VesselId == parent).Cargo.Length);
                Assert.AreEqual(2002u, fixture.Snapshot.Vessels.Single(v => v.VesselId == eva).Cargo.Single().ContainerFlightId);
                Assert.AreEqual(49875d, fixture.Snapshot.Funds);
            }
        }

        [TestMethod]
        public void WithoutADepartureTicketACrewlessParentRejectsTheEva()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2011);
                var result = Register(fixture, parent, "Bob", 2012);
                Assert.IsFalse(result.Success);
                StringAssert.Contains(result.Reason, "not aboard");
                Assert.AreNotEqual(Guid.Empty, result.RequestId);
                Assert.IsFalse(VesselStoreSystem.VesselExists(result.VesselId));
            }
        }

        [TestMethod]
        public void ATicketBelongsToItsClientSession()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2021, "Bob");
                Depart(fixture, parent, 2021);
                var teammate = Clone(fixture, "teammate", fixture.Client.ConnectionTime.Ticks);
                var reconnected = Clone(fixture, fixture.Client.UniqueIdentifier, fixture.Client.ConnectionTime.Ticks + 1);
                foreach (var other in new[] { teammate, reconnected })
                {
                    Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(other, parent, "Bob"));
                    var rejected = Register(fixture, parent, "Bob", 2022, other);
                    Assert.IsFalse(rejected.Success);
                    StringAssert.Contains(rejected.Reason, "not aboard");
                }
                var accepted = Register(fixture, parent, "Bob", 2022);
                Assert.IsTrue(accepted.Success, accepted.Reason);
            }
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void CrewAboardAnotherCraftOfTheSameAgencyIsRejectedWithOrWithoutATicket(bool viaTicket)
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2031, "Bob");
                Craft(fixture, 2033, "Bob");
                if (viaTicket) Depart(fixture, parent, 2031);
                var result = Register(fixture, parent, "Bob", 2032);
                Assert.IsFalse(result.Success);
                StringAssert.Contains(result.Reason, "already aboard another craft");
                Assert.IsFalse(VesselStoreSystem.VesselExists(result.VesselId));
            }
        }

        [TestMethod]
        public void AKerbalNameAboardAnotherAgenciesCraftDoesNotBlockTheEva()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var rival = AgencySystem.CreateAgency("Rival", "rival", "Rival").Agency.Id;
                var rivalCraft = Guid.NewGuid();
                VesselStoreSystem.CurrentVessels[rivalCraft] = new Server.System.Vessel.Classes.Vessel(Proto(rivalCraft, 2043, "Jeb"));
                AgencyVesselMap.Set(rivalCraft, rival);
                var parent = Parent(fixture, 2041, "Jeb");
                Depart(fixture, parent, 2041);
                var result = Register(fixture, parent, "Jeb", 2042);
                Assert.IsTrue(result.Success, result.Reason);
            }
        }

        [TestMethod]
        public void ATicketIsConsumedByTheRegistration()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2051, "Bob");
                Depart(fixture, parent, 2051);
                var first = Register(fixture, parent, "Bob", 2052);
                Assert.IsTrue(first.Success, first.Reason);
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
                // Take the first kerbal off the map so only the ticket (not the duplicate-crew scan) could admit a second EVA.
                VesselStoreSystem.CurrentVessels.TryRemove(first.VesselId, out _);
                var second = Register(fixture, parent, "Bob", 2053);
                Assert.IsFalse(second.Success);
                StringAssert.Contains(second.Reason, "not aboard");
            }
        }

        [TestMethod]
        public void ATicketIsDroppedWhenItsClientDisconnects()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2061, "Bob");
                Depart(fixture, parent, 2061);
                Assert.IsTrue(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
                AgencyEconomyStore.CancelPending(fixture.Client);
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
                var result = Register(fixture, parent, "Bob", 2062);
                Assert.IsFalse(result.Success);
                StringAssert.Contains(result.Reason, "not aboard");
            }
        }

        [TestMethod]
        public void NoTicketWithoutControlOrAnUpdateLockOrWithToolingOff()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                GeneralSettings.SettingsStore.AgencyVesselOwnership = true;
                var parent = Parent(fixture, 2071, "Bob");
                var foreign = AgencySystem.CreateAgency("Foreign", "foreign", "Foreign").Agency.Id;
                AgencyVesselMap.Set(parent, foreign);
                Depart(fixture, parent, 2071);
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"), "A sender that cannot control the craft leaves no ticket.");
                AgencyVesselMap.Set(parent, fixture.Client.AgencyId);
                VesselStoreSystem.CurrentVessels[parent] = new Server.System.Vessel.Classes.Vessel(Proto(parent, 2071, "Bob"));
                using (new Held(fixture, LockType.Control, parent)) SendProto(fixture.Client, parent, Proto(parent, 2071));
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"), "The Control lock alone is not an update lock.");
                VesselStoreSystem.CurrentVessels[parent] = new Server.System.Vessel.Classes.Vessel(Proto(parent, 2071, "Bob"));
                GeneralSettings.SettingsStore.AgencyTooling = false;
                using (new Held(fixture, LockType.Update, parent)) AgencyEconomyStore.RecordCrewDepartures(fixture.Client, parent, new Server.System.Vessel.Classes.Vessel(Proto(parent, 2071)));
                GeneralSettings.SettingsStore.AgencyTooling = true;
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"), "Without tooling no ticket is created.");
                // The same proto from an authorised update-lock holder does leave one.
                Depart(fixture, parent, 2071);
                Assert.IsTrue(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
            }
        }

        [DataTestMethod]
        [DataRow(LockType.Update)]
        [DataRow(LockType.UnloadedUpdate)]
        public void ATicketIsCreatedAfterTheParentsControlLockMovedToTheEva(LockType lockType)
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                GeneralSettings.SettingsStore.AgencyVesselOwnership = true;
                var parent = Parent(fixture, 2081, "Bob");
                var eva = Guid.NewGuid();
                // Vessel switch: the Control lock is already on the kerbal, never on the parent.
                using (new Held(fixture, LockType.Control, eva))
                    Depart(fixture, parent, 2081, lockType);
                Assert.IsTrue(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
                var result = Register(fixture, parent, "Bob", 2082);
                Assert.IsTrue(result.Success, result.Reason);
            }
        }

        [TestMethod]
        public void ATicketExpiresAfterTwoMinutes()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var start = DateTime.UtcNow;
                AgencyEconomyStore.UtcNow = () => start;
                var parent = Parent(fixture, 2091, "Bob");
                Depart(fixture, parent, 2091);
                AgencyEconomyStore.UtcNow = () => start.AddSeconds(121);
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, "Bob"));
                var expired = Register(fixture, parent, "Bob", 2092);
                Assert.IsFalse(expired.Success);
                StringAssert.Contains(expired.Reason, "not aboard");
                AgencyEconomyStore.UtcNow = () => start.AddSeconds(119);
                var live = Register(fixture, parent, "Bob", 2093);
                Assert.IsTrue(live.Success, live.Reason);
            }
        }

        [TestMethod]
        public void TheTicketStoreKeepsTheNewestTwoHundredFiftySix()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var names = Enumerable.Range(0, 300).Select(i => "Kerbal" + i.ToString("D3")).ToArray();
                var parent = Parent(fixture, 2101, names);
                Depart(fixture, parent, 2101);
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, names[0]));
                Assert.IsFalse(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, names[43]));
                Assert.IsTrue(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, names[44]));
                Assert.IsTrue(AgencyEconomyStore.HasCrewDeparture(fixture.Client, parent, names[299]));
                var result = Register(fixture, parent, names[299], 2102);
                Assert.IsTrue(result.Success, result.Reason);
            }
        }

        [TestMethod]
        public void ACrewmatesCargoBindingDoesNotStealTheEvaKerbalsCargoLabel()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var manifest = new ToolingManifest
                {
                    Parts = new[] { new ToolingPart { Name = "probe", UnitCost = 100 } },
                    Cargo = new[] { new ToolingCargo { Name = "cargo", Count = 1, UnitCost = 10, ContainerPartIndex = 0 }, new ToolingCargo { Name = "cargo", Count = 1, UnitCost = 25, ContainerPartIndex = 0 } }
                };
                var launch = Guid.NewGuid();
                var prepared = fixture.Execute(new EconomyCommand { Operation = EconomyOperation.PrepareLaunch, LaunchId = launch, Manifest = manifest, ManifestHash = ToolingPolicy.ManifestHash(manifest) });
                Assert.IsTrue(prepared.Success, prepared.Reason);
                var parent = Guid.NewGuid(); var raw = Proto(parent, 2111, "Bob", "Jeb");
                var message = new ClientMessageFactory().CreateNewMessageData<VesselProtoMsgData>();
                message.VesselId = parent; message.EconomyLaunchId = launch; message.EconomyLaunchToken = prepared.LaunchToken; message.EconomyManifestIndices = new[] { 0 };
                Assert.IsTrue(AgencyEconomyStore.Register(fixture.Client, message, raw, new Server.System.Vessel.Classes.Vessel(raw)).Success);
                VesselStoreSystem.CurrentVessels[parent] = new Server.System.Vessel.Classes.Vessel(raw);
                Assert.IsTrue(AgencyEconomyStore.UpdateCargoBindings(parent, new uint[] { 2111 }, new[] { Cargo("Bob", 2111), Cargo("Jeb", 2111) }));
                Assert.AreEqual(10d, fixture.Snapshot.Vessels.Single(v => v.VesselId == parent).Cargo.Single(c => c.CrewName == "Bob").UnitCost);
                // Bob steps out. The parent proto that follows binds only Jeb's item.
                using (new Held(fixture, LockType.Update, parent))
                    SendProto(fixture.Client, parent, Proto(parent, 2111, "Jeb"), m => m.EconomyCargo = new[] { Cargo("Jeb", 2111) });
                var cargo = fixture.Snapshot.Vessels.Single(v => v.VesselId == parent).Cargo;
                Assert.AreEqual(10d, cargo.Single(c => c.CrewName == "Bob").UnitCost, "Bob's label survives the binding of his crewmate.");
                Assert.AreEqual(25d, cargo.Single(c => c.CrewName == "Jeb").UnitCost);
                var result = Register(fixture, parent, "Bob", 2112);
                Assert.IsTrue(result.Success, result.Reason);
                var evaCargo = fixture.Snapshot.Vessels.Single(v => v.VesselId == result.VesselId).Cargo.Single();
                Assert.AreEqual(10d, evaCargo.UnitCost);
                Assert.AreEqual(2112u, evaCargo.ContainerFlightId);
            }
        }

        [TestMethod]
        public void BoardingBackSucceedsAfterATicketRegistration()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2121, "Bob");
                Assert.IsTrue(AgencyEconomyStore.UpdateCargoBindings(parent, new uint[] { 2121 }, new[] { Cargo("Bob", 2121) }));
                Depart(fixture, parent, 2121);
                var registered = Register(fixture, parent, "Bob", 2122);
                Assert.IsTrue(registered.Success, registered.Reason);
                var boarding = new EconomyCommand { Operation = EconomyOperation.BoardEva, VesselId = registered.VesselId, ParentVesselId = parent, CrewName = "Bob", VesselData = Encoding.UTF8.GetBytes(Proto(parent, 2121, "Bob")) };
                var result = fixture.Execute(boarding);
                Assert.IsTrue(result.Success, result.Reason);
                Assert.IsFalse(VesselStoreSystem.VesselExists(registered.VesselId));
                Assert.AreEqual(2121u, fixture.Snapshot.Vessels.Single(v => v.VesselId == parent).Cargo.Single().ContainerFlightId);
                Assert.AreEqual(49875d, fixture.Snapshot.Funds);
            }
        }

        /// <summary>A passenger may go out and in as the own kerbal while another member of the agency flies, not with a crewmate.</summary>
        [TestMethod]
        public void APassengerGoesOutAndInWhileAnotherPlayerFlies()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2141, "Bob", "Bill");
                var pilotLock = new LockDefinition(LockType.Control, Clone(fixture, "pilot", 0).PlayerName, parent);
                var avatar = new LockDefinition(LockType.Avatar, fixture.Client.PlayerName, "Bob");
                Assert.IsTrue(LockSystem.AcquireLock(pilotLock, true, out _));
                Assert.IsTrue(LockSystem.AcquireLock(avatar, false, out _));
                try
                {
                    StringAssert.Contains(Register(fixture, parent, "Bill", 2142).Reason, "another pilot");
                    var registered = Register(fixture, parent, "Bob", 2143);
                    Assert.IsTrue(registered.Success, registered.Reason);
                    VesselStoreSystem.CurrentVessels[parent] = new Server.System.Vessel.Classes.Vessel(Proto(parent, 2141, "Bill"));

                    var boarding = new EconomyCommand { Operation = EconomyOperation.BoardEva, VesselId = registered.VesselId, ParentVesselId = parent, CrewName = "Bob", VesselData = Encoding.UTF8.GetBytes(Proto(parent, 2141, "Bill", "Bob")) };
                    Assert.IsTrue(LockSystem.ReleaseLock(avatar));
                    StringAssert.Contains(fixture.Execute(boarding).Reason, "another pilot");
                    Assert.IsTrue(LockSystem.AcquireLock(avatar, false, out _));
                    var boarded = fixture.Execute(boarding);
                    Assert.IsTrue(boarded.Success, boarded.Reason);
                }
                finally
                {
                    LockSystem.ReleaseLock(avatar);
                    LockSystem.ReleaseLock(pilotLock);
                }
            }
        }

        [TestMethod]
        public void BoardingAndRecoveryNameTheirOwnOperationWhenNotAuthorized()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                var parent = Parent(fixture, 2131, "Bob");
                var board = fixture.Execute(new EconomyCommand { Operation = EconomyOperation.BoardEva, VesselId = Guid.NewGuid(), ParentVesselId = parent, CrewName = "Bob", VesselData = Encoding.UTF8.GetBytes(Proto(parent, 2131, "Bob")) });
                Assert.IsFalse(board.Success);
                Assert.AreEqual("Craft boarding is not authorized.", board.Reason);
                var recover = fixture.Execute(new EconomyCommand { Operation = EconomyOperation.Recover, VesselId = Guid.NewGuid() });
                Assert.IsFalse(recover.Success);
                Assert.AreEqual("Craft recovery is not authorized.", recover.Reason);
            }
        }

        private static void Hire(AgencyEconomyTest.Fixture fixture, string name, string state = "Available")
        {
            var path = GeneralSettings.SettingsStore.AgencyKerbalsPerAgency ? AgencyKerbalStore.KerbalPath(fixture.Client.AgencyId, name) : Path.Combine(KerbalSystem.KerbalsPath, name + ".txt");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "name = " + name + "\ntype = Crew\nstate = " + state + "\n");
        }

        private static string Walker(Guid id, uint uid, string crew, string part = "kerbalEVAfemale", bool landed = true, params string[] carried) =>
            "type = EVA\npid = " + id.ToString("N") + "\nname = " + crew + "\nlanded = " + landed + "\nroot = 0\nPART\n{\nname = " + part + "\nuid = " + uid + "\ncrew = " + crew
            + "\nMODULE\n{\nname = ModuleInventoryPart\nSTOREDPARTS\n{\n" + string.Concat(carried.Select(c => "STOREDPART\n{\npartName = " + c + "\nquantity = 1\n}\n")) + "}\n}\n}\n" + Tail;

        private static EconomyResult WalkOut(AgencyEconomyTest.Fixture fixture, Guid id, string raw, string crew)
        {
            SendProto(fixture.Client, id, raw, m => m.EconomyEvaCrew = crew);
            return LastResult(fixture.Client);
        }

        [TestMethod]
        public void AKerbalWalksOutOfTheSpaceCenterForFreeAndIsWorthNothing()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                Hire(fixture, "Ann Kerman");
                var id = Guid.NewGuid();
                var result = WalkOut(fixture, id, Walker(id, 3001, "Ann Kerman", carried: new[] { "evaChute", "evaJetpack" }), "Ann Kerman");
                Assert.IsTrue(result.Success, result.Reason);
                Assert.IsTrue(VesselStoreSystem.VesselExists(id));
                Assert.AreEqual(fixture.Client.AgencyId, AgencyVesselMap.Get(id).OwnerAgencyId);
                Assert.AreEqual(50000d, fixture.Snapshot.Funds);

                var recovery = fixture.Execute(new EconomyCommand
                {
                    Operation = EconomyOperation.Recover, VesselId = id, RecoveryFactor = 1, RecoveredParts = new[] { new RecoveryPart { FlightId = 3001, StockValue = 9999 } },
                    RecoveredCargo = new[] { new ToolingCargo { Name = "evaChute", Count = 1, UnitCost = 700 }, new ToolingCargo { Name = "evaJetpack", Count = 1, UnitCost = 700 } }
                });
                Assert.IsTrue(recovery.Success, recovery.Reason);
                Assert.AreEqual(50000d, fixture.Snapshot.Funds);
            }
        }

        [TestMethod]
        public void AKerbalThatWalkedOutDoesNotBecomeAnythingElse()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                Hire(fixture, "Ann Kerman");
                var id = Guid.NewGuid();
                Assert.IsTrue(WalkOut(fixture, id, Walker(id, 3001, "Ann Kerman"), "Ann Kerman").Success);
                string Part() => VesselStoreSystem.CurrentVessels[id].Parts.GetAllValues().Single().Fields.GetSingle("name").Value;

                SendProto(fixture.Client, id, Walker(id, 3001, "Ann Kerman", part: "Size3LargeTank"));
                Assert.AreEqual("kerbalEVAfemale", Part());
                SendProto(fixture.Client, id, Walker(id, 3001, "Ann Kerman", landed: false));
                Assert.AreEqual("False", VesselStoreSystem.CurrentVessels[id].Fields.GetSingle("landed").Value, "an ordinary version is taken");
            }
        }

        [TestMethod]
        public void NobodyGetsAnythingElseThatWay()
        {
            using (var fixture = new AgencyEconomyTest.Fixture())
            {
                Hire(fixture, "Ann Kerman");
                Hire(fixture, "Lost Kerman", "Dead");
                Hire(fixture, "Busy Kerman");
                Craft(fixture, 3101, "Busy Kerman");
                void Refused(string why, Func<Guid, string> raw, string crew = "Ann Kerman")
                {
                    var id = Guid.NewGuid();
                    var result = WalkOut(fixture, id, raw(id), crew);
                    Assert.IsFalse(result.Success, why);
                    Assert.IsFalse(VesselStoreSystem.VesselExists(id), why);
                }

                Refused("a pod that calls itself a kerbal", id => Walker(id, 3002, "Ann Kerman", part: "mk1pod.v2"));
                Refused("a kerbal in space", id => Walker(id, 3003, "Ann Kerman", landed: false));
                Refused("a part that has a price", id => Walker(id, 3004, "Ann Kerman", carried: new[] { "evaJetpack", "evaScienceKit" }));
                Refused("a second jetpack", id => Walker(id, 3005, "Ann Kerman", carried: new[] { "evaJetpack", "evaJetpack" }));
                Refused("a kerbal that nobody hired", id => Walker(id, 3006, "New Kerman"), "New Kerman");
                Refused("a dead kerbal", id => Walker(id, 3007, "Lost Kerman"), "Lost Kerman");
                Refused("a kerbal that sits in a craft", id => Walker(id, 3008, "Busy Kerman"), "Busy Kerman");
                Refused("another kerbal than it says", id => Walker(id, 3009, "Busy Kerman"));
                Refused("a craft that nobody paid", id => Proto(id, 3010, "Ann Kerman"));
            }
        }
    }
}
