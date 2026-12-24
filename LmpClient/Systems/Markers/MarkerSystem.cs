using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Markers;
using System;
using System.Linq;

namespace LmpClient.Systems.Markers
{
    /// <summary>
    /// The places that the players mark for each other, see docs/design/markers.md. The server keeps the list.
    /// </summary>
    public class MarkerSystem : MessageSystem<MarkerSystem, MarkerMessageSender, MarkerMessageHandler>
    {
        private static readonly SharedMarker[] None = new SharedMarker[0];

        private readonly MarkerWaypoints _waypoints = new MarkerWaypoints();

        public SharedMarker[] Markers { get; private set; } = None;

        /// <summary>
        /// Whether this player wants to see them on the map and in flight
        /// </summary>
        public static bool Shown
        {
            get => SettingsSystem.CurrentSettings.ShowMarkers;
            set
            {
                if (value == Shown) return;
                SettingsSystem.CurrentSettings.ShowMarkers = value;
                SettingsSystem.SaveSettings();
            }
        }

        public static bool CanMarkOwnPlace => HighLogic.LoadedSceneIsFlight && FlightGlobals.ready && FlightGlobals.ActiveVessel;

        public override string SystemName { get; } = nameof(MarkerSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            MessageSender.SendRequest();
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, ShowOnMap));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            Markers = None;
            _waypoints.Show(Markers);
        }

        public void MarkOwnPlace(string text, bool onlyAgency)
        {
            if (!CanMarkOwnPlace) return;
            var vessel = FlightGlobals.ActiveVessel;
            Set(text, onlyAgency, new MarkerPlace(vessel.mainBody, vessel.latitude, vessel.longitude, vessel.altitude, vessel.situation > Vessel.Situations.FLYING));
        }

        /// <summary>
        /// False when there is neither a planet nor an orbit at this point of the map
        /// </summary>
        public bool MarkOnMap(UnityEngine.Vector3 screenPosition, string text, bool onlyAgency)
        {
            if (!MarkerPlace.TryFindOnMap(screenPosition, out var place)) return false;
            Set(text, onlyAgency, place);
            return true;
        }

        /// <summary>
        /// The place is not sent, so that the server drops the change when somebody has just removed the marker.
        /// </summary>
        public void Change(SharedMarker marker, string text, bool onlyAgency) =>
            MessageSender.SendSet(new SharedMarker { Id = marker.Id, Text = text, AgencyId = Agency(onlyAgency) });

        public void Remove(SharedMarker marker) => MessageSender.SendRemove(marker.Id);

        /// <summary>
        /// Shows the way on the navball, or stops it.
        /// </summary>
        public void Navigate(SharedMarker marker) => _waypoints.Navigate(marker);

        public bool IsNavigating(SharedMarker marker) => _waypoints.IsNavigating(marker);

        internal void Received(SharedMarker[] markers) => Markers = markers.OrderBy(m => m.Body).ThenBy(m => m.Text).ToArray();

        private void Set(string text, bool onlyAgency, MarkerPlace place)
        {
            var marker = new SharedMarker { Id = Guid.NewGuid(), Text = text, AgencyId = Agency(onlyAgency) };
            place.WriteTo(marker);
            MessageSender.SendSet(marker);
        }

        private static Guid Agency(bool only) => only ? AgencySystem.Singleton.MyAgencyId : Guid.Empty;

        private void ShowOnMap() => _waypoints.Show(Shown ? Markers : None);
    }
}
