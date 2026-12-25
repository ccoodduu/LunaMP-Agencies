using Server.Agency;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;

namespace Server.System
{
    public static class VesselContext
    {
        public static ConcurrentDictionary<Guid, byte> RemovedVessels { get; } = new ConcurrentDictionary<Guid, byte>();

        /// <summary>
        /// This vessel was removed for good or is part of another one now. A game that has not heard of it can still send it or ask for its
        /// locks, which has no effect. Only an undocking brings a docked one back.
        /// </summary>
        public static bool IsGone(Guid vesselId) => RemovedVessels.ContainsKey(vesselId) ||
            CouplingSystem.HasJustDocked(vesselId) && !CouplingSystem.IsWaiting(vesselId) ||
            GeneralSettings.SettingsStore.AgencyVesselOwnership && AgencyVesselMap.IsAbsorbed(vesselId);
    }
}
