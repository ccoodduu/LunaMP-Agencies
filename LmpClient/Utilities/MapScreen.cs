namespace LmpClient.Utilities
{
    public static class MapScreen
    {
        /// <summary>
        /// KSP goes on saying that the map is open in the space center when somebody left the flight from there.
        /// </summary>
        public static bool IsOpen => MapView.MapIsEnabled && MapView.fetch && (HighLogic.LoadedSceneIsFlight || HighLogic.LoadedScene == GameScenes.TRACKSTATION);
    }
}
