using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Quicksave;

namespace LmpClient.Systems.Revert
{
    /// <summary>
    /// KSP's buttons to revert a flight. They ask everybody to go back to the moment before the launch, see docs/design/restore-points.md.
    /// This system is never off, because it has to know the launch after joining the server again.
    /// </summary>
    public class RevertSystem : System<RevertSystem>
    {
        private RememberedLaunch _launch;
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
            if (MainSystem.NetworkState < ClientState.Running || !SettingsSystem.ServerSettings.CanRevert ||
                QuicksaveSystem.Singleton.Homecoming.IsReverting || ToolingClient.IsResumingLaunch) return;
            _launch = new RememberedLaunch(craftFile, flag, site, crew);
            QuicksaveSystem.Singleton.TellLaunch(_launch.Id, _launch.Name);
        }

        private void Launched(Vessel vessel, ShipConstruct craft)
        {
            if (_launch != null) _launch.VesselId = vessel.id;
        }

        /// <summary>
        /// KSP only offers a revert in the flight that began with the launch, and also in that of a craft that another player just launched.
        /// </summary>
        private void OfferRevert()
        {
            if (MainSystem.NetworkState < ClientState.Connected) return;
            var isOwn = _launch != null && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == _launch.VesselId;
            FlightDriver.CanRevertToPostInit = FlightDriver.CanRevertToPrelaunch = isOwn;
            if (isOwn && FlightDriver.StartupBehaviour != FlightDriver.StartupBehaviours.NEW_FROM_FILE) _launch.TellKsp();
        }

        /// <param name="to">The editor to go to, or none for the launch</param>
        public void Ask(EditorFacility to)
        {
            if (_launch == null) return;
            _wanted = to;
            QuicksaveSystem.Singleton.ProposeRevert(_launch.Id);
        }

        /// <summary>What this player does after going back, or null when it is not about a launch of this player</summary>
        public OwnRevert MyRevert(GoBackInfo state) => _launch != null && state.Launch == _launch.Id && state.Proposer == SettingsSystem.CurrentSettings.PlayerName
            ? new OwnRevert(_launch, _wanted) : null;
    }
}
