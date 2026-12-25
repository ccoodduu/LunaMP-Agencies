using Lidgren.Network;
using LmpClient.Systems.PlayerColorSys;
using LmpCommon.Steam;
using LmpCommon.Voice;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Systems.SettingsSys
{
    [Serializable]
    public class SettingStructure
    {
        public bool VerboseDiagnostics { get; set; } = false;

        public string Language { get; set; } = "English";
        /// <summary>Everybody has this name after the installation, and a server takes each name only once</summary>
        public const string FirstName = "Player";
        public string PlayerName { get; set; } = FirstName;
        public int ConnectionTries { get; set; } = 3;
        public int InitialConnectionMsTimeout { get; set; } = 5000;
        public int SendReceiveMsInterval { get; set; } = 3;
        public int MsBetweenConnectionTries { get; set; } = 3000;
        public int HearbeatMsInterval { get; set; } = 2000;
        public bool DisclaimerAccepted { get; set; } = false;
        public Color PlayerColor { get; set; } = PlayerColorSystem.GenerateRandomColor();
        public string SelectedFlag { get; set; } = "Squad/Flags/default";
        /// <summary>The kerbal this player walked with last at the space center.</summary>
        public string WalkingKerbal { get; set; } = "";
        /// <summary>Its vessel. Another player may have put a kerbal with the same name outside meanwhile.</summary>
        public Guid WalkingVessel { get; set; }
        /// <summary>The rover that LMP put beside it. A player has at most one.</summary>
        public Guid RoverVessel { get; set; }
        /// <summary>Otherwise friends come aboard the vessel of this player without a question.</summary>
        public bool AskBeforeBoarding { get; set; } = false;
        public List<ServerEntry> Servers { get; set; } = new List<ServerEntry>();
        public int InitialConnectionSyncTimeRequests { get; set; } = 10;
        public int MaxGroupsPerPlayer { get; set; } = 1;
        public bool IgnoreSyncChecks { get; set; } = false;
        public int Mtu { get; set; } = NetPeerConfiguration.kDefaultMTU;
        public int ChatBuffer { get; set; } = 30;
        public bool AutoExpandMtu { get; set; } = false;
        public float TimeoutSeconds { get; set; } = 15;
        /// <summary>Who may join a server through this player's game, over Steam.</summary>
        public SteamGuests SteamGuests { get; set; } = SteamGuests.Friends;
        /// <summary>Where the server is that this player hosts, when it is not in the KSP folder.</summary>
        public string ServerFolder { get; set; } = "";

        /// <summary>Off until the player turns it on. Only then the microphone opens.</summary>
        public bool Voice { get; set; } = false;
        public VoiceMode VoiceMode { get; set; } = VoiceMode.HoldKey;
        /// <summary>The name of a KeyCode. KSP, the editor and FreeIva use every letter.</summary>
        public string VoiceKey { get; set; } = "RightControl";
        /// <summary>In decibels. An open microphone sends what is louder.</summary>
        public float VoiceThreshold { get; set; } = -40;
        /// <summary>Empty for the one that Windows prefers.</summary>
        public string VoiceMicrophone { get; set; } = "";
        public bool VoiceOnlyMyAgency { get; set; } = false;
        public List<VoicePlayer> VoicePlayers { get; set; } = new List<VoicePlayer>();
        /// <summary>This game adds its log when another player reports a problem.</summary>
        public bool ShareReports { get; set; } = true;
        /// <summary>The chat is in the log of the server, so this counts for everybody.</summary>
        public bool ReportsWithoutChat { get; set; } = false;
        public ServerFilters ServerFilters { get; set; } = new ServerFilters();

        /// <summary>
        /// Ids of the servers the user marked as favorite (star column) in the server list
        /// </summary>
        public List<long> FavoriteServers { get; set; } = new List<long>();

        public string CustomMasterServer { get; set; } = "";

        /// <summary>The window for new players opens by itself only once</summary>
        public bool WelcomeShown { get; set; } = false;

        /// <summary>The windows that the player has moved</summary>
        public List<WindowPlace> WindowPlaces { get; set; } = new List<WindowPlace>();

        public bool AgenciesAutoUpdate { get; set; } = false;
        public bool AgenciesRelaunchAfterUpdate { get; set; } = true;
        public int AgenciesSkippedBuild { get; set; } = 0;
        public int AgenciesFailedBuild { get; set; } = 0;

        /// <summary>
        /// Master switch for the append-only vessel-sync trace at
        /// <c>{KspPath}/Logs/LMP/VesselSyncLog.txt</c> (see
        /// <see cref="LmpClient.Diagnostics.VesselSyncDiagnostics"/>). Default on
        /// because the I/O cost is negligible (one line per wire-side vessel
        /// event, ~seconds-scale not per-frame) and the trace is the easiest
        /// way to answer "which vessels did the server send me, which got
        /// dropped and why, and which am I actually carrying right now" after
        /// a bug report. Flip to false here if you ever want it gone without
        /// having to delete the file at session start.
        /// </summary>
        public bool VesselSyncDiagnosticsEnabled { get; set; } = true;

        // Agency presentation (plan 41). All default on; each restores stock/LMP visuals when off.
        /// <summary>Tint map, tracking-station and flight presentation of visible vessels with their agency colour.</summary>
        public bool AgencyTintVessels { get; set; } = true;
        /// <summary>Show the owning agency's flag beside vessel rows in the tracking-station list.</summary>
        public bool AgencyTrackingListFlags { get; set; } = true;
        /// <summary>Launch craft that still carry the default flag with your agency's flag.</summary>
        public bool AgencyAutoCraftFlag { get; set; } = true;
        /// <summary>Draw agency nameplates over visible rival craft in flight.</summary>
        public bool AgencyNameplates { get; set; } = true;
        /// <summary>Nameplate range in km (clamped 0.2 - 25).</summary>
        public float AgencyNameplateRangeKm { get; set; } = 2.5f;
        /// <summary>Show the assigned agency's flag over launch sites.</summary>
        public bool AgencySiteFlags { get; set; } = true;
        /// <summary>Show agency flags and colours in chat and the player list.</summary>
        public bool AgencyChatPlayerList { get; set; } = true;
        public bool ShowMarkers { get; set; } = true;
        /// <summary>Show agency flags in the agency window (leaderboards, trade offers, bought designs).</summary>
        public bool AgencyWindowFlags { get; set; } = true;

        /// <summary>
        /// Debug switch for the scenario-sync trace at <c>{KspPath}/ScenarioSyncDebug.log</c> (see
        /// <see cref="LmpClient.Diagnostics.ScenarioSyncDiagnostics"/>). Off by default because
        /// it dumps the full scenario/assembly inventory on every connect. Turn it on in settings.xml
        /// when investigating a "Syncing scenarios" hang or scenarios that stop syncing.
        /// </summary>
        public bool ScenarioSyncDiagnosticsEnabled { get; set; } = false;

        /*
         * You can use this debug switches for testing purposes.
         * For example do one part or the code or another in case the debugX is on/off
         * NEVER upload the code with those switches in use as some other developer might need them!!!!!
         */

        public bool Debug1 { get; set; } = false;
        public bool Debug2 { get; set; } = false;
        public bool Debug3 { get; set; } = false;
        public bool Debug4 { get; set; } = false;
        public bool Debug5 { get; set; } = false;
        public bool Debug6 { get; set; } = false;
        public bool Debug7 { get; set; } = false;
        public bool Debug8 { get; set; } = false;
        public bool Debug9 { get; set; } = false;
    }

    [Serializable]
    public class VoicePlayer
    {
        public string Name { get; set; } = "";
        public float Volume { get; set; } = 1;
        public bool Muted { get; set; } = false;
    }

    /// <summary>X and Y are shares of the free room on the screen, from 0 to 1</summary>
    [Serializable]
    public class WindowPlace
    {
        public string Name { get; set; } = "";
        public float X { get; set; }
        public float Y { get; set; }
        public float Width { get; set; }
        public float Height { get; set; }
    }

    [Serializable]
    public class ServerEntry
    {
        public int Port { get; set; } = 8800;
        public string Name { get; set; } = "Local";
        public string Address { get; set; } = "127.0.0.1";
        public string Password { get; set; } = string.Empty;
    }

    [Serializable]
    public class ServerFilters
    {
        public bool HidePrivateServers { get; set; } = false;
        public bool HideFullServers { get; set; } = true;
        public bool HideEmptyServers { get; set; } = false;
        public bool DedicatedServersOnly { get; set; } = false;
    }
}
