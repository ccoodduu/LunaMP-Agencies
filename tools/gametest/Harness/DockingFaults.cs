using System;
using System.Linq;
using HarmonyLib;
using LmpClient.Network;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data.Vessel;

namespace LmpTestHarness
{
    /// <summary>
    /// What can go wrong between a docking and the server's answer. A command prepares it for the next docking of this player.
    /// </summary>
    internal static class DockingFaults
    {
        private static bool _losePermission, _breakOff;
        private static VesselProtoMsgData _oldCopy;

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

        /// <summary>
        /// What another player sent about a vessel as it is now arrives only after the docking to it.
        /// </summary>
        public static object OldCopy(string[] args)
        {
            var copy = NetworkMain.CliMsgFactory.CreateNewMessageData<VesselProtoMsgData>();
            copy.VesselId = new Guid(args[0]);
            copy.Data = new byte[1024 * 1024];
            VesselSerializer.SerializeVesselToArray(VesselCommands.Find(args[0]).BackupVessel(), copy.Data, out copy.NumBytes);
            _oldCopy = copy;
            return copy.NumBytes;
        }

        /// <summary>True until the docking came</summary>
        public static object Waiting(string[] args) => _losePermission || _breakOff || _oldCopy != null;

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
                if (_oldCopy != null)
                {
                    var queue = new VesselProtoQueue();
                    queue.Enqueue(_oldCopy);
                    VesselProtoSystem.Singleton.VesselProtos[_oldCopy.VesselId] = queue;
                    _oldCopy = null;
                }

                if (!_breakOff) return;
                _breakOff = false;
                FlightGlobals.ActiveVessel.parts.Last(p => p.parent && p.children.Count == 0 && p.physicalSignificance == Part.PhysicalSignificance.FULL
                    && !p.FindModuleImplementing<ModuleDockingNode>()).decouple();
            }
        }
    }
}
