using System.Collections.Concurrent;
using System.Collections.Generic;
using HarmonyLib;
using LmpClient.Network;
using LmpClient.Systems.VesselCoupleSys;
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
            lock (LateCouplings)
                for (var i = LateCouplings.Count - 1; i >= 0; i--)
                {
                    var left = LateCouplings[i].Key - Time.unscaledDeltaTime;
                    if (left > 0) LateCouplings[i] = new KeyValuePair<float, IServerMessageBase>(left, LateCouplings[i].Value);
                    else
                    {
                        VesselCoupleSystem.Singleton.EnqueueMessage(LateCouplings[i].Value);
                        LateCouplings.RemoveAt(i);
                    }
                }

            if (!_isDeaf || Time.realtimeSinceStartup < _until || _untilBoarded && FlightGlobals.ActiveVessel?.isEVA == true) return;

            _isDeaf = false;
            var pass = AccessTools.Method(typeof(NetworkReceiver), "QueueMessageToSystem");
            while (Held.TryDequeue(out var message)) pass.Invoke(null, new object[] { message });
        }

        private static readonly List<KeyValuePair<float, IServerMessageBase>> LateCouplings = new List<KeyValuePair<float, IServerMessageBase>>();
        private static float _couplingsLate;

        /// <summary>
        /// latecouplings &lt;seconds&gt;: the message with the merged vessel is large, so on a slow line it comes that much after the small ones.
        /// </summary>
        public static object SlowCouplings(string[] args) => _couplingsLate = float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);

        private static bool Prefix(IServerMessageBase msg)
        {
            if (_couplingsLate > 0 && msg.Data is VesselCoupleMsgData)
            {
                lock (LateCouplings) LateCouplings.Add(new KeyValuePair<float, IServerMessageBase>(_couplingsLate, msg));
                return false;
            }
            if (!_isDeaf || msg.MessageType != ServerMessageType.Vessel) return true;
            Held.Enqueue(msg);
            return false;
        }
    }
}
