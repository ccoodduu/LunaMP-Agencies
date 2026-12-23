using System;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.VesselCoupleSys;

namespace LmpTestHarness
{
    /// <summary>
    /// What can go wrong between a docking and the server's answer. A command prepares it for the next docking of this player.
    /// </summary>
    internal static class DockingFaults
    {
        private static bool _losePermission, _breakOff;

        public static object LosePermission(string[] args)
        {
            _losePermission = true;
            return null;
        }

        public static object BreakOff(string[] args)
        {
            _breakOff = true;
            return null;
        }

        /// <summary>True until the docking came</summary>
        public static object Waiting(string[] args) => _losePermission || _breakOff;

        [HarmonyPatch(typeof(VesselCoupleMessageSender), "SendVesselCouple")]
        private static class BeforeTheAnswer
        {
            private static void Prefix(ref Guid grantId)
            {
                if (_losePermission) grantId = Guid.NewGuid();
                _losePermission = false;
            }

            private static void Postfix()
            {
                if (!_breakOff) return;
                _breakOff = false;
                FlightGlobals.ActiveVessel.parts.Last(p => p.parent && p.children.Count == 0 && p.physicalSignificance == Part.PhysicalSignificance.FULL
                    && !p.FindModuleImplementing<ModuleDockingNode>()).decouple();
            }
        }
    }
}
