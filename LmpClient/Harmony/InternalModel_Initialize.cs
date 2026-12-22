using HarmonyLib;
using LmpCommon.Aboard;
using System.Linq;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// The seat number belongs to the kerbal and not to the vessel, so a kerbal of another player can come with the number of a seat
    /// in an earlier vessel. KSP then gives it no seat and no body. Without a number it gets the next free seat.
    /// </summary>
    [HarmonyPatch(typeof(InternalModel), nameof(InternalModel.Initialize))]
    public class InternalModel_Initialize
    {
        [HarmonyPrefix]
        private static void PrefixInitialize(InternalModel __instance, Part p)
        {
            var crew = p.protoModuleCrew.Where(k => k != null).ToList();
            var seats = CrewSeating.PossibleSeats(crew.Select(k => k.seatIdx), __instance.seats.Count);
            for (var i = 0; i < crew.Count; i++) crew[i].seatIdx = seats[i];
        }
    }
}
