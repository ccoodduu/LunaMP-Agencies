namespace LmpCommon.Ksc
{
    /// <summary>
    /// The buildings at the space center with a screen of their own, and the two that a player launches from. Sent as a number, so new ones go to
    /// the end.
    /// </summary>
    public enum KscBuilding : byte
    {
        None,
        VehicleAssembly,
        SpaceplaneHangar,
        TrackingStation,
        MissionControl,
        AstronautComplex,
        Administration,
        Research,
        LaunchPad,
        Runway
    }
}
