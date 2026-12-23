using Server.Log;
using System;
using System.Linq;

namespace Server.System.Vessel
{
    public partial class VesselDataUpdater
    {
        /// <summary>
        /// Call this when a vessel was stored, inside the transaction gate. A kerbal on EVA is in no other vessel. But only the player who
        /// went outside sends that. The pilot of the vessel may never hear of it, or have sent an older copy that arrives later.
        /// </summary>
        internal static void KeepCrewOutside(Guid vesselId, Classes.Vessel vessel)
        {
            var others = VesselStoreSystem.CurrentVessels.Where(v => v.Key != vesselId).ToArray();
            if (IsEva(vessel))
                foreach (var other in others.Where(v => !IsEva(v.Value))) TakeOut(other.Key, other.Value, vessel);
            else
                foreach (var eva in others.Where(v => IsEva(v.Value)))
                    TakeOut(vesselId, VesselStoreSystem.CurrentVessels[vesselId], eva.Value);
        }

        private static void TakeOut(Guid vesselId, Classes.Vessel vessel, Classes.Vessel eva)
        {
            // Agencies can have kerbals with the same name. KSP gives a kerbal on EVA the mission of the part it left.
            var outside = eva.Parts.GetAllValues().SelectMany(Crew).ToHashSet();
            var mission = Mission(eva.Parts.GetAllValues().First());
            var parts = vessel.Parts.GetAllValues();
            if (parts.All(p => Mission(p) != mission) || !parts.Where(p => !IsKerbal(p)).SelectMany(Crew).Any(outside.Contains)) return;

            lock (Semaphore.GetOrAdd(vesselId, new object()))
            {
                // Somebody may be writing the old one to a client at this moment.
                var changed = new Classes.Vessel(VesselStoreSystem.CurrentVessels[vesselId].ToString());
                foreach (var part in changed.Parts.GetAllValues().Where(p => !IsKerbal(p)))
                    foreach (var seat in part.Fields.GetAll().Where(f => f.Key == "crew" && outside.Contains(f.Value)).ToArray())
                        part.Fields.Remove(seat);
                VesselStoreSystem.CurrentVessels[vesselId] = changed;
            }
            LunaLog.Debug($"{string.Join(", ", outside)} left vessel {vesselId} for an EVA");
        }

        private static string Mission(Classes.Part part) => part.Fields.GetSingle("mid")?.Value;

        private static bool IsEva(Classes.Vessel vessel) => vessel.Fields.GetSingle("type")?.Value == "EVA";

        /// <summary>
        /// In a command seat the kerbal on EVA is a part of the vessel
        /// </summary>
        private static bool IsKerbal(Classes.Part part) => part.Fields.GetSingle("name")?.Value.StartsWith("kerbalEVA") == true;

        private static string[] Crew(Classes.Part part) => part.Fields.GetAll().ToArray().Where(f => f.Key == "crew").Select(f => f.Value).ToArray();
    }
}
