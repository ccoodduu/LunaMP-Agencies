using System;
using System.Linq;
using HarmonyLib;
using LmpClient.Network;
using LmpClient.Systems.Agency;
using LmpClient.Systems.VesselCoupleSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data.Vessel;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// What can go wrong between a docking and the server's answer. A command prepares it for the next docking of this player.
    /// </summary>
    internal static class DockingFaults
    {
        private static bool _losePermission, _breakOff;
        private static VesselProtoMsgData _oldCopy;
        private static float _delay, _noAnswerUntil;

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

        /// <summary>
        /// The server's answer to the next docking is handled so many seconds later.
        /// </summary>
        public static object LateAnswer(string[] args)
        {
            _delay = float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
            return null;
        }

        /// <summary>
        /// Whether the server refused a docking of this player in the last seconds.
        /// </summary>
        public static object WasRefused() => (DateTime)AccessTools.Field(typeof(DockingCoordinator), "nextTry").GetValue(null) > DateTime.UtcNow;

        /// <summary>True until the docking came</summary>
        public static object Waiting(string[] args) => _losePermission || _breakOff || _oldCopy != null || _delay > 0;

        [HarmonyPatch(typeof(VesselOwnershipClient), "Tick")]
        private static class SlowLine
        {
            private static bool Prefix() => Time.realtimeSinceStartup > _noAnswerUntil;
        }

        /// <summary>
        /// KSP would open a docked port now. The log tells what the game knew about the two ports.
        /// </summary>
        [HarmonyPatch(typeof(ModuleDockingNode), "NodeIsTooFar")]
        private static class PortsApart
        {
            private static float _last = -1;

            [HarmonyPriority(Priority.First)]
            private static void Postfix(ModuleDockingNode __instance, bool __result)
            {
                if (!__result || __instance.fsm.CurrentState != __instance.st_docked_dockee || Time.realtimeSinceStartup < _last + 1) return;
                _last = Time.realtimeSinceStartup;
                Part port = __instance.part, other = __instance.otherNode ? __instance.otherNode.part : null;
                Debug.Log($"[Harness]: Port {port.flightID} is docked and too far from {(other ? other.flightID : 0)}: " + (!other ? "" :
                    $"{Vector3.Distance(__instance.nodeTransform.position, __instance.otherNode.nodeTransform.position)} m, by design " +
                    $"{Vector3.Distance(port.orgPos, other.orgPos)} m between the parts, {Vector3.Distance(port.partTransform.position, other.partTransform.position)} m now, " +
                    $"joined {port.parent == other || other.parent == port}, vessels {port.vessel.id} {other.vessel.id}, packed {port.packed} {other.packed}, " +
                    $"velocity {(port.rb.velocity - other.rb.velocity).magnitude} m/s, last frame {Time.unscaledDeltaTime} s"));
            }
        }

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
                if (_delay > 0) _noAnswerUntil = Time.realtimeSinceStartup + _delay;
                _delay = 0;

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
