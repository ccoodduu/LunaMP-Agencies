namespace LmpClient.Systems.VesselPartSyncFieldSys
{
    /// <summary>
    /// A synced field only reaches the saved state of the part. Staging has no other message, so without this another
    /// player's engines and parachutes stay off on our screen until the vessel is loaded again.
    /// </summary>
    internal static class LivePartState
    {
        public static void Apply(PartModule module, string field, bool value)
        {
            if (!(module is ModuleEngines engine)) return;

            switch (field)
            {
                case nameof(ModuleEngines.EngineIgnited) when engine.EngineIgnited != value:
                    if (value) engine.Activate();
                    else engine.Shutdown();
                    engine.EngineIgnited = value;
                    break;
                case nameof(ModuleEngines.staged):
                    engine.staged = value;
                    break;
            }
        }

        public static void Apply(PartModule module, string field, string value)
        {
            if (!(module is ModuleParachute parachute) || field != nameof(ModuleParachute.deploymentState)) return;

            if (value == nameof(ModuleParachute.deploymentStates.CUT))
            {
                parachute.CutParachute();
            }
            else if (value != nameof(ModuleParachute.deploymentStates.STOWED))
            {
                // LMP does not see that a parachute is packed again. For other parachutes KSP asks for an engineer on our vessel.
                if (parachute is ModuleEvaChute) parachute.Repack();
                parachute.Deploy();
            }
        }
    }
}
