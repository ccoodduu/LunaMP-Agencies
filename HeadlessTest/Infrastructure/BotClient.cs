using Lidgren.Network;
using LmpCommon;
using LmpCommon.Aboard;
using LmpCommon.Agency;
using LmpCommon.Craft;
using LmpCommon.Enums;
using LmpCommon.Ksc;
using LmpCommon.Maneuvers;
using LmpCommon.Markers;
using LmpCommon.Logbook;
using LmpCommon.Missions;
using LmpCommon.Message;
using LmpCommon.Message.Client;
using LmpCommon.Message.Base;
using LmpCommon.Message.Data.Editor;
using LmpCommon.Message.Data.Aboard;
using LmpCommon.Message.Data.Admin;
using LmpCommon.Message.Data.Agency;
using LmpCommon.Message.Data.Chat;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Data.Marker;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Data.Quicksave;
using LmpCommon.Quicksave;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Data.PlayerConnection;
using LmpCommon.Message.Data.PlayerStatus;
using LmpCommon.Message.Data.Scenario;
using LmpCommon.Message.Data.Settings;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Data.Report;
using LmpCommon.Message.Data.Voice;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Locks;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using LmpCommon.Report;
using LmpCommon.Time;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Text;
using System.Threading.Tasks;

namespace HeadlessTest.Infrastructure;

internal sealed record CommNetEndpointBot(Guid VesselId, Guid OwnerAgencyId, long OwnershipRevision);
internal sealed record CommNetPreferenceBot(CommNetEndpointBot Source, bool AcceptAll, IReadOnlyList<CommNetEndpointBot> Targets);
internal sealed record CommNetMapSnapshot(int Generation, bool Ready, long Revision, IReadOnlyList<CommNetEndpointBot> Endpoints, IReadOnlyList<CommNetPreferenceBot> Preferences) : BotSnapshot(Generation);
internal sealed record CommNetResultBot(int Generation, Guid RequestId, bool Success, string Reason) : BotSnapshot(Generation);
internal sealed record EconomyStateBot(int Generation, EconomySnapshot State) : BotSnapshot(Generation);
internal sealed record EconomyResultBot(int Generation, EconomyResult Result) : BotSnapshot(Generation);
internal sealed record VisibilityStateBot(int Generation, VisibilitySnapshot State) : BotSnapshot(Generation);
internal sealed record VisibilityResultBot(int Generation, Guid RequestId, bool Success, string Reason) : BotSnapshot(Generation);
internal abstract record BotSnapshot(int Generation);
internal sealed record StatusSnapshot(int Generation, NetConnectionStatus Status, string Reason) : BotSnapshot(Generation);
internal sealed record HandshakeSnapshot(int Generation, HandshakeReply Response, string Reason, long ServerStartTime) : BotSnapshot(Generation);
internal sealed record AgencySnapshot(Guid Id, string Name, bool IsSolo, IReadOnlyList<string> Members, double Funds, float Science);
internal sealed record SiteAssignmentSnapshot(string SiteId, Guid AgencyId);
internal sealed record AgencySyncSnapshot(int Generation, Guid MyAgencyId, IReadOnlyList<AgencySnapshot> Agencies,
    bool LaunchSitesReady, long LaunchSitesRevision, IReadOnlyList<SiteAssignmentSnapshot> LaunchSites) : BotSnapshot(Generation);
internal sealed record AgencyUpsertSnapshot(int Generation, AgencySnapshot Agency) : BotSnapshot(Generation);
internal sealed record AgencyReplySnapshot(int Generation, bool Success, string Message) : BotSnapshot(Generation);
internal sealed record JoinRequestSnapshot(int Generation, Guid AgencyId, string PlayerIdentity) : BotSnapshot(Generation);
internal sealed record ChatSnapshot(int Generation, string From, string Text, ChatChannel Channel, Guid AgencyId) : BotSnapshot(Generation);

internal sealed record KerbalSnapshot(string Name, string ConfigNodeText)
{
    /// <summary>Crew of another agency: the game shows it in that agency's craft, but nobody can use it.</summary>
    public bool Foreign => ConfigNodeText.Contains("type = Unowned", StringComparison.Ordinal);
}
internal sealed record KerbalRosterSnapshot(int Generation, IReadOnlyList<KerbalSnapshot> Kerbals) : BotSnapshot(Generation);
internal sealed record KerbalProtoSnapshot(int Generation, KerbalSnapshot Kerbal) : BotSnapshot(Generation);
internal sealed record ModsRequestSnapshot(int Generation) : BotSnapshot(Generation);
internal sealed record KerbalLockSnapshot(int Generation, string Kerbal, string Player) : BotSnapshot(Generation);
internal sealed record ControlSnapshot(int Generation, Guid VesselId, string Player, bool Granted, string Reason) : BotSnapshot(Generation);
internal sealed record OwnershipResultSnapshot(int Generation, Guid RequestId, Guid VesselId, bool Success, string Reason) : BotSnapshot(Generation);
internal sealed record DockStatusSnapshot(int Generation, Guid RequestId, Guid SourceVesselId, Guid TargetVesselId,
    Guid RequesterAgencyId, DockConsentStatus Status, long ExpiresUtcTicks, string Reason, Guid OperationId, Guid GrantId) : BotSnapshot(Generation);
internal sealed record VesselProtoSnapshot(int Generation, Guid VesselId, string Text) : BotSnapshot(Generation);
internal sealed record VesselCoupleSnapshot(int Generation, Guid VesselId, Guid CoupledVesselId) : BotSnapshot(Generation);
internal sealed record VesselRemoveSnapshot(int Generation, Guid VesselId, Guid Boarded) : BotSnapshot(Generation);
internal sealed record VesselOwnerSnapshot(Guid VesselId, Guid OwnerAgencyId, IReadOnlyList<Guid> CoOwners, VesselDockingPolicy Policy);
internal sealed record OwnershipMapSnapshot(int Generation, bool Ready, long Revision, IReadOnlyList<VesselOwnerSnapshot> Records) : BotSnapshot(Generation);
internal sealed record ScenarioSnapshot(int Generation, IReadOnlyDictionary<string, string> Modules) : BotSnapshot(Generation);
internal sealed record SettingsSnapshot(int Generation, bool HideCraft, bool RelaysNeedAgreement, bool ClaimLaunchSites, bool CanRevert, GameDifficulty Difficulty) : BotSnapshot(Generation);
internal sealed record ContractLockSnapshot(int Generation, string Player, bool Held) : BotSnapshot(Generation);
internal sealed record ContractsSnapshot(int Generation, IReadOnlyList<Guid> Contracts) : BotSnapshot(Generation);
internal sealed record ProgressSnapshot(int Generation, string Kind, double Total = 0, int Counted = 0) : BotSnapshot(Generation);
internal sealed record MilestoneSnapshot(int Generation, string Id, string ConfigNodeText) : BotSnapshot(Generation);
internal sealed record SharedCraftsSnapshot(int Generation, IReadOnlyList<SharedCraftInfo> Crafts) : BotSnapshot(Generation);
internal sealed record SharedCraftSnapshot(int Generation, Guid Id, int Number, string Author, string Text) : BotSnapshot(Generation);
internal sealed record BuilderLeftSnapshot(int Generation, string Player, bool Launched, IReadOnlyList<string> LostParts) : BotSnapshot(Generation);
internal sealed record RoleSnapshot(int Generation, LockType Role, string Player, bool Granted) : BotSnapshot(Generation);
internal sealed record OrderSnapshot(int Generation, OrderKind Kind, string Player, string Name, string Value) : BotSnapshot(Generation);
internal sealed record LocksSnapshot(int Generation, IReadOnlyList<string> Locks) : BotSnapshot(Generation);
internal sealed record AvatarSnapshot(int Generation, string Kerbal, string Player, bool Taken) : BotSnapshot(Generation);
internal sealed record AboardSnapshot(int Generation, Guid VesselId, string Player, string Kerbal, float X) : BotSnapshot(Generation);
internal sealed record FlightPlanSnapshot(int Generation, Guid VesselId, IReadOnlyList<PlannedManeuver> Maneuvers) : BotSnapshot(Generation);
internal sealed record MarkerRefusedSnapshot(int Generation, MarkerRefusal Reason) : BotSnapshot(Generation);
internal sealed record MarkersSnapshot(int Generation, IReadOnlyList<SharedMarker> Markers) : BotSnapshot(Generation);
internal sealed record MemorySnapshot(int Generation, string Players) : BotSnapshot(Generation);
internal sealed record PropSnapshot(int Generation, Guid VesselId, string Player, uint Part, PropState State) : BotSnapshot(Generation);
internal sealed record HatchSnapshot(int Generation, Guid VesselId, uint Part, bool Open) : BotSnapshot(Generation);
internal sealed record ControlRequestSnapshot(int Generation, Guid VesselId, string Player, AboardRole Role) : BotSnapshot(Generation);
internal sealed record RideSnapshot(int Generation, Guid VesselId, string Player, RideKind Kind, string Other, string Kerbal, string Craft, RideRefusal Refusal) : BotSnapshot(Generation);
internal sealed record ControlRefusedSnapshot(int Generation, Guid VesselId, string Player, bool TimeIsOver) : BotSnapshot(Generation);
internal sealed record SharedClockSnapshot(int Generation, int Revision, SharedClockState State, int Id, string Proposer, string Slowest,
    SharedClockNotice Notice, IReadOnlyList<string> Missing, ClockSegment Segment) : BotSnapshot(Generation);
internal sealed record SubspacesSnapshot(int Generation, IReadOnlyList<double> Times) : BotSnapshot(Generation);
internal sealed record NewSubspaceSnapshot(int Generation, double Time) : BotSnapshot(Generation);
internal sealed record AdminReplySnapshot(int Generation, AdminResponse Response) : BotSnapshot(Generation);
internal sealed record MissionsSnapshot(int Generation, string Ticks) : BotSnapshot(Generation);
internal sealed record GoalsSnapshot(int Generation, IReadOnlyList<Goal> Goals) : BotSnapshot(Generation);
internal sealed record LogSnapshot(int Generation, bool FromStart, IReadOnlyList<MissionLogEntry> Entries) : BotSnapshot(Generation);
internal sealed record QuicksaveSnapshot(int Generation, GoBackInfo Info) : BotSnapshot(Generation)
{
    public override string ToString() => $"{Info.State} {Info.Id} by {Info.Proposer}, missing {string.Join(", ", Info.Missing)}, {Info.Notice} {string.Join(", ", Info.NoticePlayers)}";
}
internal sealed record VoiceSnapshot(int Generation, string Player, ushort Number, byte[][] Frames) : BotSnapshot(Generation);
internal sealed record ReportRequestSnapshot(int Generation, int Id, string AskedBy, long ServerTime, bool LeaveOutChat, bool StaysOnServer, string[] Players) : BotSnapshot(Generation);
internal sealed record ReportPartSnapshot(int Generation, int Id, string Owner, ReportPartState State, int Number, int Count, byte[] Piece) : BotSnapshot(Generation);
internal sealed record ReportRefusedSnapshot(int Generation, int Seconds) : BotSnapshot(Generation);
internal sealed record ReportStoredSnapshot(int Generation, int Id, string File) : BotSnapshot(Generation);
internal sealed record CaptureSnapshot(int Generation, int Id) : BotSnapshot(Generation);
internal sealed record PlaceSnapshot(int Generation, PlayerPlace Place) : BotSnapshot(Generation);
internal sealed record BuildingSnapshot(int Generation, string Player, KscBuilding Building) : BotSnapshot(Generation);
internal sealed record PlayerLeftSnapshot(int Generation, string Player) : BotSnapshot(Generation);

/// <summary>Real protocol client. All retained state is copied before pooled messages are recycled.</summary>
internal sealed class BotClient : IAsyncDisposable
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(20);
    private readonly object _gate = new();
    private readonly object _factoryGate = new();
    private readonly ClientMessageFactory _outgoing = new();
    private readonly ServerMessageFactory _incoming = new();
    private readonly List<BotSnapshot> _pending = new();
    private readonly List<ChatSnapshot> _chatHistory = new();
    private readonly List<KerbalProtoSnapshot> _kerbalHistory = new();
    private readonly Queue<string> _transcript = new();
    private TaskCompletionSource<bool> _changed = NewSignal();
    private Exception _fault;
    private NetClient _peer;
    private CancellationTokenSource _pumpCancellation;
    private Task _pump;
    private Func<string, bool> _expectedDisconnectReason;
    private int _generation;

    public string Name { get; }
    public string Identity { get; }
    public int Generation => _generation;
    public string Transcript { get { lock (_gate) return string.Join(Environment.NewLine, _transcript); } }
    public IReadOnlyList<ChatSnapshot> ChatSnapshots { get { lock (_gate) { ThrowIfFaulted(); return _chatHistory.ToArray(); } } }
    public IReadOnlyList<KerbalProtoSnapshot> KerbalProtos { get { lock (_gate) { ThrowIfFaulted(); return _kerbalHistory.ToArray(); } } }
    public BotClient(string name, string identity) { Name = name; Identity = identity; }
    private static TaskCompletionSource<bool> NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task<AgencySyncSnapshot> ConnectAsync(int port, CancellationToken cancellationToken = default)
    {
        await OpenConnectionAsync(port, cancellationToken);
        var handshake = await HandshakeAsync(AgenciesBuild.Number, cancellationToken);
        _serverStartTime = handshake.ServerStartTime;
        if (handshake.Response != HandshakeReply.HandshookSuccessfully)
            throw new InvalidOperationException($"{Name} handshake rejected: {handshake.Response}: {handshake.Reason}");
        var sync = await WaitForAsync<AgencySyncSnapshot>(_ => true, cancellationToken);
        if (sync.MyAgencyId == Guid.Empty) throw new InvalidOperationException($"{Name} received empty agency membership");
        return sync;
    }

    /// <summary>Like <see cref="ConnectAsync"/>, for a handshake that the server is expected to refuse. Returns the reason.</summary>
    public async Task<string> ConnectRefusedAsync(int port, CancellationToken cancellationToken = default)
    {
        await OpenConnectionAsync(port, cancellationToken);
        ArmExpectedDisconnect(_ => true);
        _ = HandshakeAsync(AgenciesBuild.Number, cancellationToken);
        return (await WaitForDisconnectAsync(cancellationToken)).Reason;
    }

    /// <summary>Handshakes with the given agencies build. The server is expected to refuse it and then close the connection, so that disconnect is armed as expected.</summary>
    public async Task<HandshakeSnapshot> ConnectRejectedAsync(int port, int agenciesBuild, CancellationToken cancellationToken = default)
    {
        await OpenConnectionAsync(port, cancellationToken);
        ArmExpectedDisconnect(reason => reason.Contains("Agencies build mismatch", StringComparison.Ordinal));
        return await HandshakeAsync(agenciesBuild, cancellationToken);
    }

    private async Task OpenConnectionAsync(int port, CancellationToken cancellationToken)
    {
        await StopPeerAsync();
        lock (_gate)
        {
            _generation++;
            _fault = null;
            _expectedDisconnectReason = null;
            // Prior generations remain in the transcript/history but cannot satisfy a new wait.
            _pending.Clear();
        }
        var generation = _generation;
        var configuration = new NetPeerConfiguration("LMP")
        {
            LocalAddress = IPAddress.Loopback,
            AutoFlushSendQueue = true,
            ConnectionTimeout = 15,
            SuppressUnreliableUnorderedAcks = true,
            PingInterval = 1
        };
        var peer = _peer = new NetClient(configuration);
        _pumpCancellation = new CancellationTokenSource();
        peer.Start();
        _pump = Task.Run(() => ReceiveAsync(peer, generation, _pumpCancellation.Token));
        var hail = peer.CreateMessage();
        hail.Write(string.Empty);
        peer.Connect(new IPEndPoint(IPAddress.Loopback, port), hail);
        await WaitForAsync<StatusSnapshot>(s => s.Status == NetConnectionStatus.Connected, cancellationToken);
    }

    private Task<HandshakeSnapshot> HandshakeAsync(int agenciesBuild, CancellationToken cancellationToken)
    {
        Send<HandshakeCliMsg, HandshakeRequestMsgData>(d =>
        {
            d.PlayerName = Name;
            d.UniqueIdentifier = Identity;
            d.KspVersion = "1.12.5";
            d.AgenciesBuild = agenciesBuild;
        });
        return WaitForAsync<HandshakeSnapshot>(_ => true, cancellationToken);
    }

    public void ArmExpectedDisconnect(Func<string, bool> reasonMatches)
    {
        ArgumentNullException.ThrowIfNull(reasonMatches);
        lock (_gate) { ThrowIfFaulted(); _expectedDisconnectReason = reasonMatches; }
    }

    public Task<StatusSnapshot> WaitForDisconnectAsync(CancellationToken cancellationToken = default)
        => WaitForAsync<StatusSnapshot>(s => s.Status == NetConnectionStatus.Disconnected, cancellationToken);

    public void Forget() { lock (_gate) { ThrowIfFaulted(); _pending.Clear(); } }
    public void RequestScenarios() => Send<ScenarioCliMsg, ScenarioRequestMsgData>(_ => { });
    public IReadOnlyList<BotSnapshot> Unread { get { lock (_gate) { ThrowIfFaulted(); return _pending.ToArray(); } } }
    public IReadOnlyList<string> ProgressKinds { get { lock (_gate) { ThrowIfFaulted(); return _pending.OfType<ProgressSnapshot>().Select(p => p.Kind).ToArray(); } } }
    public void SendContract(Guid contract, string text) => Send<ShareProgressCliMsg, ShareProgressContractsMsgData>(d =>
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        d.Contracts = new[] { new ContractInfo { ContractGuid = contract, Data = bytes, NumBytes = bytes.Length } };
        d.ContractCount = 1;
    });
    public void SendScienceSubject(string id, string text) => Send<ShareProgressCliMsg, ShareProgressScienceSubjectMsgData>(d =>
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        d.ScienceSubject = new ScienceSubjectInfo { Id = id, Data = bytes, NumBytes = bytes.Length };
    });
    public IReadOnlyList<Guid> UnreadContracts { get { lock (_gate) { ThrowIfFaulted(); return _pending.OfType<ContractsSnapshot>().SelectMany(c => c.Contracts).ToArray(); } } }
    public void SendFunds(double change, string reason = "Headless") => Send<ShareProgressCliMsg, ShareProgressFundsMsgData>(d => { d.Change = change; d.Reason = reason; });
    public void SendMilestone(string id, string text) => Send<ShareProgressCliMsg, ShareProgressAchievementsMsgData>(d =>
    {
        d.Id = id;
        d.Data = Encoding.UTF8.GetBytes(text);
        d.NumBytes = d.Data.Length;
        d.Details = null;
    });
    public void UpgradeBuilding(string id, int level, float part) => Send<ShareProgressCliMsg, ShareProgressFacilityUpgradeMsgData>(d => { d.FacilityId = id; d.Level = level; d.NormLevel = part; });
    public void SendStrategy(string name, string text) => Send<ShareProgressCliMsg, ShareProgressStrategyMsgData>(d =>
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        d.Strategy = new StrategyInfo { Name = name, Data = bytes, NumBytes = bytes.Length };
    });
    public void SendExperimentalPart(string part, int count) => Send<ShareProgressCliMsg, ShareProgressExperimentalPartMsgData>(d => { d.PartName = part; d.Count = count; });
    public void OpenCraft(Guid craft, string text, bool sph = false) => Send<EditorCliMsg, EditorOpenMsgData>(d =>
    {
        Fill(d, craft, 0, text);
        d.Sph = sph;
    });
    public void ChangeCraft(Guid craft, int number, string text, params string[] inHand) => Send<EditorCliMsg, EditorCraftMsgData>(d => Fill(d, craft, number, text, inHand));
    public void HoldParts(Guid craft, params string[] inHand) => Send<EditorCliMsg, EditorHandMsgData>(d =>
    {
        d.CraftId = craft;
        d.InHand = inHand;
    });
    public void JoinCraft(Guid craft) => Send<EditorCliMsg, EditorJoinMsgData>(d => d.CraftId = craft);
    public void LeaveCraft(bool launched) => Send<EditorCliMsg, EditorLeaveMsgData>(d => d.Launched = launched);
    public void RequestCrafts() => Send<EditorCliMsg, EditorListMsgData>(_ => { });
    private void Fill(EditorCraftMsgData d, Guid craft, int number, string text, params string[] inHand)
    {
        d.CraftId = craft;
        d.PlayerName = Name;
        d.Number = number;
        d.InHand = inHand;
        d.Data = CraftText.Pack(text);
        d.NumBytes = d.Data.Length;
    }
    public void AcquireContractLock() => Send<LockCliMsg, LockAcquireMsgData>(d => { d.Lock = new LockDefinition(LockType.Contract, Name); d.Force = false; });
    public void LeaveAgency() => Send<AgencyCliMsg, AgencyLeaveMsgData>(_ => { });
    public void RequestSettings() => Send<SettingsCliMsg, SettingsRequestMsgData>(_ => { });
    public void SharedClock(SharedClockAction action, int id = 0, double rate = 0, double target = 0, bool physics = false)
        => Send<WarpCliMsg, SharedClockRequestMsgData>(d => { d.Action = action; d.Id = id; d.Rate = rate; d.Target = target; d.Physics = physics; });
    public void Quicksave(QuicksaveAction action, int id = 0, string craft = "") => Send<QuicksaveCliMsg, QuicksaveRequestMsgData>(d => { d.Action = action; d.Id = id; d.Craft = craft; });
    public void SendPlace(int capture, double time, PlayerPlace place) => Send<QuicksaveCliMsg, QuicksavePlaceMsgData>(d => { d.Id = capture; d.Time = time; d.Place = place; });
    public void RequestSubspaces() => Send<WarpCliMsg, WarpSubspacesRequestMsgData>(_ => { });
    public void CreateSubspace(double time) => Send<WarpCliMsg, WarpNewSubspaceMsgData>(d => { d.PlayerCreator = Name; d.ServerTimeDifference = time; });
    /// <summary>The universal time of a player who is in the furthest subspace</summary>
    public async Task<double> UniversalTimeAsync(CancellationToken cancellationToken)
    {
        RequestSubspaces();
        var difference = (await WaitForAsync<SubspacesSnapshot>(_ => true, cancellationToken)).Times.Max();
        return TimeSpan.FromTicks(DateTime.UtcNow.Ticks - _serverStartTime).TotalSeconds + difference;
    }
    private long _serverStartTime;
    public void RequestKerbals() => Send<KerbalCliMsg, KerbalsRequestMsgData>(_ => { });
    public void RequestVessels() => Send<VesselCliMsg, VesselSyncMsgData>(d => { d.VesselIds = Array.Empty<Guid>(); d.VesselsCount = 0; });
    public void Undock(Guid vessel, uint part, Guid newVessel) => Send<VesselCliMsg, VesselUndockMsgData>(d =>
    {
        d.VesselId = vessel; d.PartFlightId = part; d.NewVesselId = newVessel; d.DockedInfoName = "Undocked"; d.DockedInfoRootPartUId = part; d.DockedInfoVesselType = 0;
    });
    public void RemoveCoupledVessel(Guid vessel) => Send<VesselCliMsg, VesselRemoveMsgData>(d => { d.VesselId = vessel; d.AddToKillList = false; d.Reason = "Coupled/Docked"; d.BoardedVesselId = Guid.Empty; });
    public void AcquireControl(Guid vessel, bool force = false) => Send<LockCliMsg, LockAcquireMsgData>(d =>
    {
        d.Lock = new LockDefinition(LockType.Control, Name, vessel);
        d.Force = force;
    });
    public void AcquireKerbal(string kerbal) => Send<LockCliMsg, LockAcquireMsgData>(d =>
    {
        d.Lock = new LockDefinition(LockType.Kerbal, Name, kerbal);
        d.Force = true;
    });
    public void AcquireAvatar(string kerbal) => Send<LockCliMsg, LockAcquireMsgData>(d =>
    {
        d.Lock = new LockDefinition(LockType.Avatar, Name, kerbal);
        d.Force = false;
    });
    public void SendMods(string mods) => Send<HandshakeCliMsg, HandshakeModsMsgData>(d => d.Mods = mods);
    public void RequestLocks() => Send<LockCliMsg, LockListRequestMsgData>(_ => { });
    public void SendAboard(Guid vessel, string kerbal, float x) => Send<AboardCliMsg, AboardStateMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = Name; d.KerbalName = kerbal; d.Posture = AboardPosture.Walking; d.Position[0] = x;
    });
    public void MoveHatch(Guid vessel, uint part, bool open) => Send<AboardCliMsg, AboardHatchMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = Name; d.PartFlightId = part; d.Open = open;
    });
    public void HoldProp(Guid vessel, uint part, string player = null) => Send<AboardCliMsg, AboardPropMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = player ?? Name; d.PartFlightId = part; d.State = PropState.Held;
    });
    public void RequestControl(Guid vessel, AboardRole role = AboardRole.Pilot) => Send<AboardCliMsg, AboardControlRequestMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = Name; d.Role = role;
    });
    public void AcquireRole(Guid vessel, LockType role) => Send<LockCliMsg, LockAcquireMsgData>(d => { d.Lock = new LockDefinition(role, Name, vessel); d.Force = true; });
    public void Order(Guid vessel, OrderKind kind, string name = null, string value = null) => Send<AboardCliMsg, AboardOrderMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = Name; d.Kind = kind; d.Name = name; d.Value = value; d.TargetVesselId = Guid.Empty;
    });
    public void AnswerControl(Guid vessel, string player, bool granted, bool timeIsOver = false, AboardRole role = AboardRole.Pilot) => Send<AboardCliMsg, AboardControlAnswerMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = player; d.Granted = granted; d.TimeIsOver = timeIsOver; d.Role = role;
    });
    public void Ride(RideKind kind, Guid vessel, string other = "", string kerbal = "", string craft = "", string player = null) => Send<AboardCliMsg, AboardRideMsgData>(d =>
    {
        d.VesselId = vessel; d.PlayerName = player ?? Name; d.Kind = kind; d.OtherPlayer = other; d.KerbalName = kerbal; d.CraftName = craft; d.Refusal = RideRefusal.None; d.FromHome = false;
    });
    public void RemoveVessel(Guid vessel, Guid boarded = default, string reason = "Recovered") => Send<VesselCliMsg, VesselRemoveMsgData>(d =>
    {
        d.VesselId = vessel; d.AddToKillList = true; d.Reason = reason; d.BoardedVesselId = boarded;
    });
    public void UploadVessel(Guid vessel, string text) => Send<VesselCliMsg, VesselProtoMsgData>(d =>
    {
        d.VesselId = vessel;
        d.Data = Encoding.UTF8.GetBytes(text);
        d.NumBytes = d.Data.Length;
        d.ForceReload = false;
        d.Reason = "Headless ownership fixture";
        // Messages come from a pool and keep the values of an earlier launch.
        d.EconomyLaunchId = d.EconomyLaunchToken = d.EconomyParentVesselId = d.EconomySplitOperationId = d.TradeEntitlementId = Guid.Empty;
        d.EconomyManifestIndices = Array.Empty<int>(); d.EconomySplitParentData = Array.Empty<byte>(); d.EconomyEvaCrew = null; d.EconomyCargo = null;
    });
    public void SendPlan(Guid vessel, params PlannedManeuver[] maneuvers) => Send<VesselCliMsg, VesselFlightPlanMsgData>(d => { d.VesselId = vessel; d.Maneuvers = maneuvers; });
    public void RequestMarkers() => Send<MarkerCliMsg, MarkerRequestMsgData>(_ => { });
    public void SetMarker(SharedMarker marker) => Send<MarkerCliMsg, MarkerSetMsgData>(d => d.Marker = marker);
    public void RemoveMarker(Guid marker) => Send<MarkerCliMsg, MarkerRemoveMsgData>(d => d.MarkerId = marker);
    public void SendStatus(string status, string vessel, KscBuilding building = KscBuilding.None) => Send<PlayerStatusCliMsg, PlayerStatusSetMsgData>(d =>
    {
        d.PlayerStatus.PlayerName = Name; d.PlayerStatus.StatusText = status; d.PlayerStatus.VesselText = vessel; d.PlayerStatus.Building = building;
    });
    public void RequestStatuses() => Send<PlayerStatusCliMsg, PlayerStatusRequestMsgData>(_ => { });
    public void Kick(string password, string player) => Send<AdminCliMsg, AdminKickMsgData>(d => { d.AdminPassword = password; d.PlayerName = player; d.Reason = "Headless"; });
    public void SetVoice(bool takesPart, bool onlyMyAgency = false) => Send<VoiceCliMsg, VoiceStateMsgData>(d => { d.TakesPart = takesPart; d.OnlyMyAgency = onlyMyAgency; });
    public void Speak(int number, params byte[][] frames) => Speak(number, false, frames);
    public void Speak(int number, bool onlyMyAgency, params byte[][] frames) => Send<VoiceCliMsg, VoiceSoundMsgData>(d =>
    { d.PlayerName = "Somebody else"; d.Number = (ushort)number; d.OnlyMyAgency = onlyMyAgency; d.Frames = frames; });
    public void ReportProblem(string text) => Send<ReportCliMsg, ReportBeginMsgData>(d => d.Text = text);
    public void LeaveChatOutOfReports() => Send<ReportCliMsg, ReportWithoutChatMsgData>(_ => { });
    public void SendReportPiece(int report, int number, int count, byte[] piece, ReportPartState state = ReportPartState.Coming) => Send<ReportCliMsg, ReportPartMsgData>(d =>
    { d.ReportId = report; d.Owner = "Somebody else"; d.State = state; d.Number = number; d.Count = count; d.Piece = piece; });
    public void RequestLogbook() => Send<LogbookCliMsg, LogbookRequestMsgData>(_ => { });
    public void ChangeGoal(GoalAction action, Guid goal, string text = "") => Send<LogbookCliMsg, LogbookGoalChangeMsgData>(d => { d.Action = action; d.GoalId = goal; d.Text = text; });
    public void TickMission(MissionId mission, byte step, bool done) => Send<LogbookCliMsg, LogbookMissionTickMsgData>(d => { d.Mission = (byte)mission; d.Step = step; d.Done = done; });
    public void SendSituation(Guid vessel, string name, string situation, string body, string type = "Ship") => Send<VesselCliMsg, VesselUpdateMsgData>(d =>
    {
        d.VesselId = vessel; d.Name = name; d.Type = type; d.Situation = situation; d.BodyName = body;
        d.LandedAt = d.DisplayLandedAt = d.AutoCleanReason = "";
    });
    public void SendPosition(Guid vessel, string body, double altitude, double speed) => Send<VesselCliMsg, VesselPositionMsgData>(d =>
    {
        d.VesselId = vessel; d.BodyName = body; d.LatLonAlt[2] = altitude; d.VelocityVector[0] = speed; d.VelocityVector[1] = d.VelocityVector[2] = 0;
        d.CenterOfMass[0] = d.CenterOfMass[1] = d.CenterOfMass[2] = float.NaN;
    });
    public Guid OwnershipCommand(VesselOwnershipOperation operation, Guid vessel, Guid target = default, VesselDockingPolicy policy = VesselDockingPolicy.Nobody)
    {
        var request = Guid.NewGuid();
        Send<AgencyCliMsg, AgencyVesselOwnershipCommandMsgData>(d =>
        {
            d.RequestId = request; d.VesselId = vessel; d.TargetAgencyId = target; d.Operation = operation; d.DockingPolicy = policy;
        });
        return request;
    }
    public Guid ConfigureCommNet(CommNetOperation operation, Guid vessel, Guid target = default, bool enabled = false)
    {
        var request = Guid.NewGuid();
        Send<AgencyCliMsg, AgencyCommNetCommandMsgData>(d => { d.RequestId = request; d.Operation = operation; d.VesselId = vessel; d.TargetVesselId = target; d.Enabled = enabled; });
        return request;
    }
    public void UploadPaidVessel(Guid vessel, string text, Guid launch, Guid token, int[] indices, Guid tradeEntitlement = default)
        => Send<VesselCliMsg, VesselProtoMsgData>(d =>
        {
            d.VesselId = vessel; d.Data = Encoding.UTF8.GetBytes(text); d.NumBytes = d.Data.Length; d.ForceReload = false; d.Reason = "Headless paid launch";
            d.EconomyLaunchId = launch; d.EconomyLaunchToken = token; d.EconomyManifestIndices = indices; d.TradeEntitlementId = tradeEntitlement;
        });
    private Guid _economySession;
    private long _economySequence;
    public Guid SendEconomy(EconomyCommand command)
    {
        if (command.RequestId == Guid.Empty) command.RequestId = Guid.NewGuid();
        lock (_gate) { if (command.SessionId == Guid.Empty) command.SessionId = _economySession; if (command.Sequence == 0) command.Sequence = ++_economySequence; }
        Send<AgencyCliMsg, AgencyEconomyCommandMsgData>(d => d.Command = command);
        return command.RequestId;
    }
    public Guid SetVisibility(VisibilityOperation operation, Guid target, Guid vessel = default, bool enabled = false, VisibilityOverride rule = VisibilityOverride.Inherit, long ownershipRevision = 0)
    {
        var request = Guid.NewGuid();
        Send<AgencyCliMsg, AgencyVisibilityCommandMsgData>(d => { d.RequestId = request; d.Operation = operation; d.TargetAgencyId = target; d.VesselId = vessel; d.Enabled = enabled; d.Rule = rule; d.ExpectedOwnershipRevision = ownershipRevision; });
        return request;
    }
    private static T CopyEconomy<T>(T data) => Newtonsoft.Json.JsonConvert.DeserializeObject<T>(Newtonsoft.Json.JsonConvert.SerializeObject(data));
    public Guid RequestDock(Guid source, Guid target)
    {
        var request = Guid.NewGuid();
        Send<AgencyCliMsg, AgencyDockRequestMsgData>(d => { d.RequestId = request; d.SourceVesselId = source; d.TargetVesselId = target; });
        return request;
    }
    public void AnswerDock(Guid request, bool accept) => Send<AgencyCliMsg, AgencyDockResponseMsgData>(d => { d.RequestId = request; d.Accept = accept; });
    public void CompleteDock(Guid operation, Guid grant, Guid dominant, uint dominantPart, Guid weak, uint weakPart, string merged)
        => Send<VesselCliMsg, VesselCoupleMsgData>(d =>
        {
            d.OperationId = operation; d.GrantId = grant; d.VesselId = dominant; d.PartFlightId = dominantPart;
            d.CoupledVesselId = weak; d.CoupledPartFlightId = weakPart; d.Trigger = (int)CoupleTrigger.DockingNode;
            d.SubspaceId = 0; d.MergedVesselData = Encoding.UTF8.GetBytes(merged);
        });
    public void SendAdmin(string password, AgencyAdminOp operation, Guid agency, string argument)
        => Send<AgencyCliMsg, AgencyAdminOpMsgData>(data =>
        {
            data.AdminPassword = password;
            data.Op = operation;
            data.TargetAgencyId = agency;
            data.StringArg = argument;
            data.NumericArg = 0;
        });
    public void SendKerbal(string name, string configNodeText) => Send<KerbalCliMsg, KerbalProtoMsgData>(d =>
    {
        var bytes = Encoding.UTF8.GetBytes(configNodeText);
        d.Kerbal = new KerbalInfo { KerbalName = name, KerbalData = bytes, NumBytes = bytes.Length };
    });

    public async Task DisconnectForReconnectAsync(CancellationToken cancellationToken = default)
    {
        const string reason = "Headless reconnect";
        ArmExpectedDisconnect(received => received == reason);
        _peer.Disconnect(reason);
        await WaitForDisconnectAsync(cancellationToken);
    }

    public void CreateAgency(string name) => Send<AgencyCliMsg, AgencyCreateMsgData>(d => d.Name = name);
    public void RequestJoin(Guid agency) => Send<AgencyCliMsg, AgencyJoinRequestMsgData>(d => d.AgencyId = agency);
    public void ApproveJoin(Guid agency, string playerIdentity) => Send<AgencyCliMsg, AgencyApproveJoinMsgData>(d =>
    {
        d.AgencyId = agency;
        d.PlayerUniqueId = playerIdentity;
    });
    public void SendChat(string text, ChatChannel channel, Guid agency) => Send<ChatCliMsg, ChatMsgData>(d =>
    {
        d.From = Name;
        d.Text = text;
        d.Relay = true;
        d.Channel = channel;
        d.AgencyId = agency;
    });

    private void Send<TMessage, TData>(Action<TData> fill)
        where TMessage : class, IMessageBase where TData : class, IMessageData
    {
        lock (_gate) ThrowIfFaulted();
        lock (_factoryGate)
        {
            var message = _outgoing.CreateNew<TMessage, TData>();
            try
            {
                fill((TData)message.Data);
                ((MessageData)message.Data).MajorVersion = LmpVersioning.MajorVersion;
                ((MessageData)message.Data).MinorVersion = LmpVersioning.MinorVersion;
                ((MessageData)message.Data).BuildVersion = LmpVersioning.BuildVersion;
                message.Data.ReceiveTime = 0;
                message.Data.SentTime = DateTime.UtcNow.Ticks;
                var packet = _peer.CreateMessage(message.GetMessageSize());
                message.Serialize(packet);
                var result = _peer.SendMessage(packet, message.NetDeliveryMethod, message.Channel);
                Record($"send generation={_generation} type={typeof(TData).Name} channel={message.Channel} result={result}");
                if (result == NetSendResult.FailedNotConnected || result == NetSendResult.Dropped)
                    throw new InvalidOperationException($"{Name} send failed: {result}");
            }
            finally { message.Recycle(); }
        }
    }

    public async Task<T> WaitForAsync<T>(Func<T, bool> predicate, CancellationToken cancellationToken = default) where T : BotSnapshot
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(OperationTimeout);
        var generation = _generation;
        try
        {
            while (true)
            {
                Task changed;
                lock (_gate)
                {
                    ThrowIfFaulted();
                    var index = _pending.FindIndex(item => item.Generation == generation && item is T typed && predicate(typed));
                    if (index >= 0)
                    {
                        var found = (T)_pending[index];
                        _pending.RemoveAt(index);
                        return found;
                    }
                    changed = _changed.Task;
                }
                await changed.WaitAsync(deadline.Token);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"{Name} generation {generation}: waiting for {typeof(T).Name}.{Environment.NewLine}{Transcript}");
        }
    }

    private async Task ReceiveAsync(NetClient peer, int generation, CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                while (peer.ReadMessage(out var packet))
                {
                    try
                    {
                        if (packet.MessageType == NetIncomingMessageType.StatusChanged)
                        {
                            var status = (NetConnectionStatus)packet.ReadByte();
                            var reason = packet.ReadString();
                            lock (_gate)
                            {
                                if (status == NetConnectionStatus.Disconnected && !cancellationToken.IsCancellationRequested)
                                {
                                    if (_expectedDisconnectReason == null || !_expectedDisconnectReason(reason))
                                        throw new InvalidOperationException($"Unexpected {Name} disconnect: {reason}");
                                    _expectedDisconnectReason = null;
                                }
                            }
                            Publish(new StatusSnapshot(generation, status, reason));
                        }
                        else if (packet.MessageType == NetIncomingMessageType.Data)
                        {
                            lock (_factoryGate)
                            {
                                var message = _incoming.Deserialize(packet, DateTime.UtcNow.Ticks);
                                try
                                {
                                    if (message.VersionMismatch) throw new InvalidOperationException($"{Name} protocol version mismatch");
                                    var snapshot = Snapshot(message.Data, generation);
                                    if (snapshot != null) Publish(snapshot);
                                }
                                finally { message.Recycle(); }
                            }
                        }
                        else if (packet.MessageType == NetIncomingMessageType.ErrorMessage)
                            throw new InvalidOperationException($"{Name} transport error: {packet.ReadString()}");
                    }
                    finally { peer.Recycle(packet); }
                }
                await Task.Delay(5, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception error)
        {
            lock (_gate) { _fault = error; Pulse(); }
            Record($"failure {error}");
        }
    }

    private static AgencySnapshot CopyAgency(AgencyInfo agency)
        => new(agency.Id, agency.Name, agency.IsSolo, Array.AsReadOnly(agency.MemberUniqueIds.ToArray()), agency.Funds, agency.Science);
    private static VesselOwnerSnapshot CopyOwnership(VesselOwnershipRecord record)
        => new(record.VesselId, record.OwnerAgencyId, Array.AsReadOnly(record.CoOwnerAgencyIds.ToArray()), record.DockingPolicy);
    private static KerbalSnapshot CopyKerbal(KerbalInfo kerbal)
        => new(kerbal.KerbalName, Encoding.UTF8.GetString(kerbal.KerbalData, 0, kerbal.NumBytes));
    private static IReadOnlyList<KerbalSnapshot> CopyRoster(KerbalReplyMsgData roster)
    {
        if (roster.KerbalsCount < 0 || roster.KerbalsCount > roster.Kerbals.Length)
            throw new InvalidOperationException("Invalid kerbal reply count");
        // Factory arrays retain capacity across uses; only Count entries belong to this reply.
        return Array.AsReadOnly(roster.Kerbals.Take(roster.KerbalsCount).Select(CopyKerbal).ToArray());
    }
    private static BotSnapshot Snapshot(IMessageData data, int generation) => data switch
    {
        AgencyCommNetResultMsgData d => new CommNetResultBot(generation, d.RequestId, d.Success, d.Reason),
        AgencyCommNetSnapshotMsgData d => new CommNetMapSnapshot(generation, d.Ready, d.Revision,
            Array.AsReadOnly(d.Endpoints.Select(e => new CommNetEndpointBot(e.VesselId, e.OwnerAgencyId, e.OwnershipRevision)).ToArray()),
            Array.AsReadOnly(d.Preferences.Select(p => new CommNetPreferenceBot(new CommNetEndpointBot(p.Source.VesselId, p.Source.OwnerAgencyId, p.Source.OwnershipRevision), p.AcceptAll,
                Array.AsReadOnly(p.Targets.Select(e => new CommNetEndpointBot(e.VesselId, e.OwnerAgencyId, e.OwnershipRevision)).ToArray()))).ToArray())),
        AgencyEconomySnapshotMsgData d => new EconomyStateBot(generation, CopyEconomy(d.Snapshot)),
        AgencyEconomyResultMsgData d => new EconomyResultBot(generation, CopyEconomy(d.Result)),
        AgencyVisibilitySnapshotMsgData d => new VisibilityStateBot(generation, CopyEconomy(new VisibilitySnapshot { Ready = d.Ready, Revision = d.Revision, Endpoints = d.Endpoints, AgencyGrants = d.AgencyGrants, CraftOverrides = d.CraftOverrides })),
        AgencyVisibilityResultMsgData d => new VisibilityResultBot(generation, d.RequestId, d.Success, d.Reason),
        ScenarioDataMsgData d => new ScenarioSnapshot(generation, d.ScenariosData.Take(d.ScenarioCount)
            .ToDictionary(s => s.Module, s => Encoding.UTF8.GetString(s.Data, 0, s.NumBytes))),
        SettingsReplyMsgData d => new SettingsSnapshot(generation, d.AgencyHideCraft, d.AgencyCommNetPerAgency && d.AgencyCommNetOptIn, d.AgencyLaunchSitesPerAgency && d.AgencyClaimLaunchSites, d.CanRevert, d.GameDifficulty),
        ShareProgressContractsMsgData d => new ContractsSnapshot(generation, d.Contracts.Take(d.ContractCount).Select(c => c.ContractGuid).ToArray()),
        ShareProgressAchievementsMsgData d => new MilestoneSnapshot(generation, d.Id, Encoding.UTF8.GetString(d.Data, 0, d.NumBytes)),
        EditorCraftMsgData d => new SharedCraftSnapshot(generation, d.CraftId, d.Number, d.PlayerName, CraftText.Unpack(d.Data, d.NumBytes)),
        EditorListMsgData d => new SharedCraftsSnapshot(generation, d.Crafts),
        EditorLeaveMsgData d => new BuilderLeftSnapshot(generation, d.PlayerName, d.Launched, d.LostParts),
        ShareProgressFundsMsgData d => new ProgressSnapshot(generation, "funds", d.Funds, d.Counted),
        ShareProgressScienceMsgData _ => new ProgressSnapshot(generation, "science"),
        ShareProgressReputationMsgData _ => new ProgressSnapshot(generation, "reputation"),
        ShareProgressFacilityUpgradeMsgData _ => new ProgressSnapshot(generation, "building"),
        ShareProgressStrategyMsgData _ => new ProgressSnapshot(generation, "strategy"),
        ShareProgressExperimentalPartMsgData _ => new ProgressSnapshot(generation, "experimental part"),
        AdminReplyMsgData d => new AdminReplySnapshot(generation, d.Response),
        ReportRequestMsgData d => new ReportRequestSnapshot(generation, d.ReportId, d.AskedBy, d.ServerTime, d.LeaveOutChat, d.StaysOnServer, d.Players),
        ReportPartMsgData d => new ReportPartSnapshot(generation, d.ReportId, d.Owner, d.State, d.Number, d.Count, d.Piece),
        ReportRefusedMsgData d => new ReportRefusedSnapshot(generation, d.Seconds),
        ReportStoredMsgData d => new ReportStoredSnapshot(generation, d.ReportId, d.File),
        VoiceSoundMsgData d => new VoiceSnapshot(generation, d.PlayerName, d.Number, d.Frames),
        LogbookGoalsMsgData d => new GoalsSnapshot(generation, d.Goals),
        LogbookMissionsMsgData d => new MissionsSnapshot(generation, string.Join(", ", d.Ticks.Select(t => $"{t.Mission}.{t.Step + 1} {t.Players.Replace(", ", "+")}"))),
        LogbookEntriesMsgData d => new LogSnapshot(generation, d.FromStart, d.Entries),
        SharedClockStateMsgData d => new SharedClockSnapshot(generation, d.Info.Revision, d.Info.State, d.Info.Id, d.Info.Proposer, d.Info.Slowest, d.Info.Notice, d.Info.Missing, d.Info.Segment),
        WarpSubspacesReplyMsgData d => new SubspacesSnapshot(generation, Array.AsReadOnly(d.Subspaces.Take(d.SubspaceCount).Select(s => s.SubspaceTime).ToArray())),
        QuicksaveStateMsgData d => new QuicksaveSnapshot(generation, d.Info),
        QuicksaveCaptureMsgData d => new CaptureSnapshot(generation, d.Id),
        QuicksavePlaceMsgData d => new PlaceSnapshot(generation, d.Place),
        WarpNewSubspaceMsgData d => new NewSubspaceSnapshot(generation, d.ServerTimeDifference),
        PlayerStatusSetMsgData d => new BuildingSnapshot(generation, d.PlayerStatus.PlayerName, d.PlayerStatus.Building),
        PlayerStatusReplyMsgData { PlayerStatusCount: 1 } d => new BuildingSnapshot(generation, d.PlayerStatus[0].PlayerName, d.PlayerStatus[0].Building),
        PlayerConnectionLeaveMsgData d => new PlayerLeftSnapshot(generation, d.PlayerName),
        LockAcquireMsgData d when d.Lock.Type == LockType.Kerbal => new KerbalLockSnapshot(generation, d.Lock.KerbalName, d.Lock.PlayerName),
        LockAcquireMsgData d when d.Lock.Type == LockType.Control => new ControlSnapshot(generation, d.Lock.VesselId, d.Lock.PlayerName, true, string.Empty),
        LockAcquireMsgData d when d.Lock.Type == LockType.Contract => new ContractLockSnapshot(generation, d.Lock.PlayerName, true),
        LockReleaseMsgData d when d.Lock.Type == LockType.Contract => new ContractLockSnapshot(generation, d.Lock.PlayerName, false),
        LockAcquireDeniedMsgData d when d.Lock.Type == LockType.Control => new ControlSnapshot(generation, d.Lock.VesselId, d.Lock.PlayerName, false, d.Reason),
        LockReleaseMsgData d when d.Lock.Type == LockType.Control => new ControlSnapshot(generation, d.Lock.VesselId, d.Lock.PlayerName, false, "released"),
        LockAcquireMsgData d when d.Lock.Type == LockType.Avatar => new AvatarSnapshot(generation, d.Lock.KerbalName, d.Lock.PlayerName, true),
        LockReleaseMsgData d when d.Lock.Type == LockType.Avatar => new AvatarSnapshot(generation, d.Lock.KerbalName, d.Lock.PlayerName, false),
        LockAcquireMsgData d when AboardRoles.IsRole(d.Lock.Type) => new RoleSnapshot(generation, d.Lock.Type, d.Lock.PlayerName, true),
        LockReleaseMsgData d when AboardRoles.IsRole(d.Lock.Type) => new RoleSnapshot(generation, d.Lock.Type, d.Lock.PlayerName, false),
        AboardOrderMsgData d => new OrderSnapshot(generation, d.Kind, d.PlayerName, d.Name, d.Value),
        LockListReplyMsgData d => new LocksSnapshot(generation, Array.AsReadOnly(d.Locks.Take(d.LocksCount).Select(l => l.ToString()).ToArray())),
        AboardStateMsgData d => new AboardSnapshot(generation, d.VesselId, d.PlayerName, d.KerbalName, d.Position[0]),
        VesselFlightPlanMsgData d => new FlightPlanSnapshot(generation, d.VesselId, Array.AsReadOnly(d.Maneuvers)),
        MarkerRefusedMsgData d => new MarkerRefusedSnapshot(generation, d.Reason),
        MarkerListMsgData d => new MarkersSnapshot(generation, Array.AsReadOnly(d.Markers)),
        AboardMemoryMsgData d => new MemorySnapshot(generation, string.Join(", ", d.Kerbals.Zip(d.Players, (kerbal, player) => $"{kerbal} was {player}"))),
        AboardPropMsgData d => new PropSnapshot(generation, d.VesselId, d.PlayerName, d.PartFlightId, d.State),
        AboardHatchMsgData d => new HatchSnapshot(generation, d.VesselId, d.PartFlightId, d.Open),
        AboardRideMsgData d => new RideSnapshot(generation, d.VesselId, d.PlayerName, d.Kind, d.OtherPlayer, d.KerbalName, d.CraftName, d.Refusal),
        AboardControlRequestMsgData d => new ControlRequestSnapshot(generation, d.VesselId, d.PlayerName, d.Role),
        AboardControlAnswerMsgData d => new ControlRefusedSnapshot(generation, d.VesselId, d.PlayerName, d.TimeIsOver),
        AgencyVesselOwnershipResultMsgData d => new OwnershipResultSnapshot(generation, d.RequestId, d.VesselId, d.Success, d.Reason),
        AgencyDockStatusMsgData d => new DockStatusSnapshot(generation, d.RequestId, d.SourceVesselId, d.TargetVesselId, d.RequesterAgencyId, d.Status, d.ExpiresUtcTicks, d.Reason, d.OperationId, d.GrantId),
        AgencyVesselMapSyncMsgData d => new OwnershipMapSnapshot(generation, d.OwnershipSnapshotPresent, d.OwnershipRevision, Array.AsReadOnly(d.OwnershipSnapshotPresent ? d.OwnershipRecords.Select(CopyOwnership).ToArray() : d.VesselIds.Select((id, index) => new VesselOwnerSnapshot(id, d.AgencyIds[index], Array.Empty<Guid>(), VesselDockingPolicy.Nobody)).ToArray())),
        AgencyVesselMapEntryMsgData d => new OwnershipMapSnapshot(generation, d.OwnershipSnapshotPresent, d.OwnershipRevision, Array.AsReadOnly(!d.OwnershipSnapshotPresent ? new[] { new VesselOwnerSnapshot(d.VesselId, d.AgencyId, Array.Empty<Guid>(), VesselDockingPolicy.Nobody) } : d.OwnershipRecord == null ? Array.Empty<VesselOwnerSnapshot>() : new[] { CopyOwnership(d.OwnershipRecord) })),
        VesselCoupleMsgData d => new VesselCoupleSnapshot(generation, d.VesselId, d.CoupledVesselId),
        VesselRemoveMsgData d => new VesselRemoveSnapshot(generation, d.VesselId, d.BoardedVesselId),
        VesselProtoMsgData d => new VesselProtoSnapshot(generation, d.VesselId, Encoding.UTF8.GetString(d.Data, 0, d.NumBytes)),
        KerbalReplyMsgData d => new KerbalRosterSnapshot(generation, CopyRoster(d)),
        KerbalProtoMsgData d => new KerbalProtoSnapshot(generation, CopyKerbal(d.Kerbal)),
        HandshakeModsRequestMsgData _ => new ModsRequestSnapshot(generation),
        HandshakeReplyMsgData d => new HandshakeSnapshot(generation, d.Response, d.Reason, d.ServerStartTime),
        AgencySyncAllMsgData d => new AgencySyncSnapshot(generation, d.MyAgencyId, Array.AsReadOnly(d.Agencies.Select(CopyAgency).ToArray()),
            d.LaunchSitesSnapshotPresent, d.LaunchSitesRevision,
            Array.AsReadOnly(d.LaunchSites.Select(site => new SiteAssignmentSnapshot(site.SiteId, site.AgencyId)).ToArray())),
        AgencyUpsertMsgData d => new AgencyUpsertSnapshot(generation, CopyAgency(d.Agency)),
        AgencyReplyMsgData d => new AgencyReplySnapshot(generation, d.Success, d.Message),
        AgencyJoinRequestPostedMsgData d => new JoinRequestSnapshot(generation, d.Request.AgencyId, d.Request.PlayerUniqueId),
        ChatMsgData d => new ChatSnapshot(generation, d.From, d.Text, d.Channel, d.AgencyId),
        _ => null
    };

    private void Publish(BotSnapshot snapshot)
    {
        lock (_gate)
        {
            if (_pending.Count >= 4096 || _chatHistory.Count >= 4096 || _kerbalHistory.Count >= 4096)
                throw new InvalidOperationException("Bot snapshot capacity exceeded; refusing to lose negative assertion evidence");
            if (snapshot is EconomyStateBot economy)
            {
                if (_economySession != economy.State.SessionId) { _economySession = economy.State.SessionId; _economySequence = economy.State.LastSequence; }
                else _economySequence = Math.Max(_economySequence, economy.State.LastSequence);
            }
            _pending.Add(snapshot);
            if (snapshot is ChatSnapshot chat) _chatHistory.Add(chat);
            if (snapshot is KerbalProtoSnapshot kerbal) _kerbalHistory.Add(kerbal);
            Record($"receive {snapshot}");
            Pulse();
        }
    }
    private void Pulse() { var signal = _changed; _changed = NewSignal(); signal.TrySetResult(true); }
    private void ThrowIfFaulted() { if (_fault != null) throw new InvalidOperationException($"{Name} receive pump failed", _fault); }
    private void Record(string line)
    {
        lock (_gate)
        {
            while (_transcript.Count >= 1000) _transcript.Dequeue();
            _transcript.Enqueue($"{DateTime.UtcNow:O} {Name}: {line}");
        }
    }

    private async Task StopPeerAsync()
    {
        if (_peer == null) return;
        var errors = new List<Exception>();
        const string reason = "Headless fixture cleanup";
        try
        {
            // Lidgren's peer shutdown resets reliable channels before its final ACK-processing
            // heartbeat. Let the normal loop remove the connection before shutting down.
            if (_peer.Status == NetPeerStatus.Running)
            {
                lock (_gate) _expectedDisconnectReason = received => received == reason;
                _peer.Disconnect(reason);
                using var disconnectDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (_peer.ConnectionsCount != 0)
                    await Task.Delay(10, disconnectDeadline.Token);
            }
        }
        catch (OperationCanceledException error)
        {
            errors.Add(new TimeoutException($"{Name}: connection removal timed out during cleanup", error));
        }
        catch (Exception error) { errors.Add(error); }
        finally
        {
            // Pump cleanup must still run when disconnect fails or times out. Keep each step
            // independent so a cancellation/await failure cannot skip token disposal.
            try { if (_pumpCancellation != null) await _pumpCancellation.CancelAsync(); }
            catch (Exception error) { errors.Add(error); }
            try { if (_pump != null) await _pump.WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (Exception error) { errors.Add(error); }
            finally
            {
                _pumpCancellation?.Dispose();
                _pumpCancellation = null;
                if (_pump?.IsCompleted != false) _pump = null;
            }
        }

        // Never fall back to the unsafe active-connection Shutdown path. Keep the peer
        // reference if removal failed, allowing a later DisposeAsync attempt to finish it.
        if (_peer.ConnectionsCount == 0)
        {
            try
            {
                _peer.Shutdown(reason);
                using var shutdownDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (_peer.Status != NetPeerStatus.NotRunning)
                    await Task.Delay(10, shutdownDeadline.Token);
            }
            catch (OperationCanceledException error)
            {
                errors.Add(new TimeoutException($"{Name}: peer shutdown timed out during cleanup", error));
            }
            catch (Exception error) { errors.Add(error); }
        }
        if (_peer.Status == NetPeerStatus.NotRunning)
            _peer = null;
        else
        {
            var retained = $"{Name}: transport retained for cleanup retry; status={_peer.Status} connections={_peer.ConnectionsCount}. Active connections cannot be forcibly shut down safely.";
            Record(retained);
            errors.Add(new InvalidOperationException(retained));
        }
        if (errors.Count != 0) throw new AggregateException($"{Name} cleanup failed", errors);
    }
    public async ValueTask DisposeAsync()
    {
        await StopPeerAsync();
        lock (_gate) ThrowIfFaulted();
    }
}
