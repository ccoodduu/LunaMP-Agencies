using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Quicksave;
using System.Collections.Generic;

namespace LmpClient.Systems.Revert
{
    /// <summary>
    /// KSP's buttons to revert a flight. They ask everybody to go back to the moment before the launch, see docs/design/restore-points.md.
    /// This system is never off, because it has to know the launch after joining the server again.
    /// </summary>
    public class RevertSystem : System<RevertSystem>
    {
        /// <summary>The last ones, newest first</summary>
        private readonly List<RememberedLaunch> _launches = new List<RememberedLaunch>();
        /// <summary>That of the vessel that KSP will create next, and that of the vessel that this player flies. Both can be null.</summary>
        private RememberedLaunch _next, _flying;
        private EditorFacility _wanted;

        public override string SystemName { get; } = nameof(RevertSystem);

        protected override bool AlwaysEnabled => true;

        public RevertSystem()
        {
            GameEvents.onFlightReady.Add(OfferRevert);
            VesselAssemblyEvent.onAssembledVessel.Add(Launched);
        }

        /// <summary>
        /// The game is about to load the flight of a new craft. Nothing has been paid yet.
        /// </summary>
        public void Launching(string craftFile, string flag, string site, VesselCrewManifest crew)
        {
            if (QuicksaveSystem.Singleton.Homecoming.IsReverting || ToolingClient.IsResumingLaunch) return;
            _next = null;
            if (MainSystem.NetworkState < ClientState.Running || !SettingsSystem.ServerSettings.CanRevert) return;
            _next = new RememberedLaunch(craftFile, flag, site, crew);
            _launches.Insert(0, _next);
            if (_launches.Count > GoBackInfo.KnownLaunches) _launches.RemoveAt(GoBackInfo.KnownLaunches);
            QuicksaveSystem.Singleton.TellLaunch(_next.Id, _next.Name);
        }

        private void Launched(Vessel vessel, ShipConstruct craft)
        {
            if (_next != null) _next.VesselId = vessel.id;
        }

        /// <summary>
        /// KSP only offers a revert in the flight that began with the launch, and also in that of a craft that another player just launched.
        /// </summary>
        private void OfferRevert()
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;
            _flying = FlightGlobals.ActiveVessel ? _launches.Find(l => l.VesselId == FlightGlobals.ActiveVessel.id) : null;
            FlightDriver.CanRevertToPostInit = FlightDriver.CanRevertToPrelaunch = _flying != null;
            if (_flying != null && FlightDriver.StartupBehaviour != FlightDriver.StartupBehaviours.NEW_FROM_FILE) _flying.TellKsp();
        }

        /// <param name="to">The editor to go to, or none for the launch</param>
        public void Ask(EditorFacility to)
        {
            if (_flying == null) return;
            _wanted = to;
            QuicksaveSystem.Singleton.ProposeRevert(_flying.Id);
        }

        /// <summary>What this player does after going back, or null when it is not about a launch of this player</summary>
        public OwnRevert MyRevert(GoBackInfo state)
        {
            var launch = state.Proposer == SettingsSystem.CurrentSettings.PlayerName ? _launches.Find(l => l.Id == state.Launch) : null;
            if (launch == null) return null;
            _next = launch;
            return new OwnRevert(launch, _wanted);
        }
    }
}
