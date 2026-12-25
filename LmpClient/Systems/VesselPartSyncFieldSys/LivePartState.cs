namespace LmpClient.Systems.VesselPartSyncFieldSys
{
    /// <summary>
    /// A synced field only reaches the saved state of the part. Staging has no other message, so without this another
    /// player's engines and parachutes stay off on our screen until the vessel is loaded again.
    /// The saved state of a vessel that flew out of sight still leads to its modules. Unity has destroyed them, and KSP throws when they are used.
    /// </summary>
    internal static class LivePartState
    {
        public static void Apply(PartModule module, string field, bool value)
        {
            if (!module || !(module is ModuleEngines engine)) return;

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
            if (!module || !(module is ModuleParachute parachute) || field != nameof(ModuleParachute.deploymentState)) return;

            if (value == nameof(ModuleParachute.deploymentStates.CUT))
            {
                parachute.CutParachute();
            }
            else
            {
                Pack(parachute);
                if (value == nameof(ModuleParachute.deploymentStates.STOWED)) parachute.Disarm();
                else parachute.Deploy();
            }
        }

        /// <summary>Whether we repeat what the owner of the parachute did.</summary>
        internal static bool Packing { get; private set; }

        /// <summary>
        /// KSP only lets an engineer pack a parachute. It would look for one on our vessel and not on that of its owner.
        /// </summary>
        private static void Pack(ModuleParachute parachute)
        {
            var rules = HighLogic.CurrentGame.Parameters.CustomParams<GameParameters.AdvancedParams>();
            var kerbalsHaveSkills = rules.EnableKerbalExperience;
            rules.EnableKerbalExperience = false;
            Packing = true;
            try
            {
                parachute.Repack();
            }
            finally
            {
                Packing = false;
                rules.EnableKerbalExperience = kerbalsHaveSkills;
            }
        }
    }
}
