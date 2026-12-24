using LmpClient.Systems.Quicksave;

namespace LmpClient.Systems.Revert
{
    /// <summary>
    /// The last step of the player who reverts. The universe is that before the launch, and this player is in the space center.
    /// </summary>
    public class OwnRevert
    {
        private readonly RememberedLaunch _launch;
        private readonly EditorFacility _editor;
        private bool _asked;

        public OwnRevert(RememberedLaunch launch, EditorFacility editor)
        {
            _launch = launch;
            _editor = editor;
        }

        /// <summary>
        /// May be called again until the scene changes. The economy of an agency has to be there and to confirm the price before KSP launches.
        /// </summary>
        public void Begin()
        {
            var isFirst = !_asked;
            _asked = true;
            if (_editor != EditorFacility.None)
            {
                if (isFirst) _launch.Edit(_editor);
                return;
            }

            if (isFirst)
            {
                QuicksaveSystem.Singleton.TellLaunch(_launch.Id, _launch.Name);
                // KSP sets this when it really begins, and that can be later than the call.
                FlightDriver.newShipToLoadPath = "";
            }

            if (FlightDriver.newShipToLoadPath == "") _launch.Launch();
        }

        public bool IsDone => _editor == EditorFacility.None
            ? HighLogic.LoadedSceneIsFlight && FlightGlobals.ready && FlightGlobals.ActiveVessel
            : HighLogic.LoadedSceneIsEditor && EditorLogic.fetch && EditorLogic.fetch.ship != null;
    }
}
