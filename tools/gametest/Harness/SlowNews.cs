using System;
using System.Collections.Concurrent;
using HarmonyLib;
using Lidgren.Network;
using LmpClient.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Interface;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// deaf &lt;seconds&gt;: everything about vessels arrives only after that, in the same order. deaf 0 ends it, and deaf boarding ends when the
    /// kerbal outside climbs in. So a scenario can do something before this game hears what another player did.
    /// </summary>
    [HarmonyPatch(typeof(NetworkReceiver), "QueueMessageToSystem")]
    internal static class SlowNews
    {
        private static readonly ConcurrentQueue<IServerMessageBase> Held = new ConcurrentQueue<IServerMessageBase>();
        private static volatile bool _isDeaf;
        private static bool _untilBoarded;
        private static float _until;

        public static object Deaf(string[] args)
        {
            _untilBoarded = args[0] == "boarding";
            _until = _untilBoarded ? 0 : Time.realtimeSinceStartup + float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
            _isDeaf = true;
            return null;
        }

        public static void Update()
        {
            if (!BehindCoupling.IsEmpty && DateTime.UtcNow > _lineIsFree)
            {
                Debug.Log($"[Harness]: passes on {BehindCoupling.Count} messages");
                _passes = true;
                while (BehindCoupling.TryDequeue(out var late)) AccessTools.Method(typeof(NetworkReceiver), "QueueMessageToSystem").Invoke(null, new object[] { late });
                _passes = false;
            }

            if (!_isDeaf || Time.realtimeSinceStartup < _until || _untilBoarded && FlightGlobals.ActiveVessel?.isEVA == true) return;

            _isDeaf = false;
            var pass = AccessTools.Method(typeof(NetworkReceiver), "QueueMessageToSystem");
            while (Held.TryDequeue(out var message)) pass.Invoke(null, new object[] { message });
        }

        private static readonly ConcurrentQueue<IServerMessageBase> BehindCoupling = new ConcurrentQueue<IServerMessageBase>();
        private static double _couplingsLate;
        private static DateTime _lineIsFree;
        [ThreadStatic] private static bool _passes;

        /// <summary>
        /// latecouplings &lt;seconds&gt;: the message with the merged vessel is large, so on a slow line it takes that long. What has to stay in order
        /// waits behind it, but positions and the like do not.
        /// </summary>
        public static object SlowCouplings(string[] args) => _couplingsLate = double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);

        private static bool Prefix(IServerMessageBase msg)
        {
            if (_passes) return true;
            if (_couplingsLate > 0 && msg.Data is VesselCoupleMsgData && BehindCoupling.IsEmpty) _lineIsFree = DateTime.UtcNow.AddSeconds(_couplingsLate);
            if ((_couplingsLate > 0 || !BehindCoupling.IsEmpty) && msg.MessageType == ServerMessageType.Vessel && msg.NetDeliveryMethod == NetDeliveryMethod.ReliableOrdered)
            {
                var waits = DateTime.UtcNow < _lineIsFree || !BehindCoupling.IsEmpty;
                var proto = msg.Data as VesselProtoMsgData;
                Debug.Log($"[Harness]: {(waits ? "holds back" : "lets through")} {msg.Data.GetType().Name} of {((VesselBaseMsgData)msg.Data).VesselId} {proto?.Reason} {proto?.NumBytes}");
                if (waits)
                {
                    BehindCoupling.Enqueue(msg);
                    return false;
                }
            }
            if (!_isDeaf || msg.MessageType != ServerMessageType.Vessel) return true;
            Held.Enqueue(msg);
            return false;
        }
    }
}
