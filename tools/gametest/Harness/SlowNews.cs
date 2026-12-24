using System.Collections.Concurrent;
using HarmonyLib;
using LmpClient.Network;
using LmpCommon.Enums;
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
            if (!_isDeaf || Time.realtimeSinceStartup < _until || _untilBoarded && FlightGlobals.ActiveVessel?.isEVA == true) return;

            _isDeaf = false;
            var pass = AccessTools.Method(typeof(NetworkReceiver), "QueueMessageToSystem");
            while (Held.TryDequeue(out var message)) pass.Invoke(null, new object[] { message });
        }

        private static bool Prefix(IServerMessageBase msg)
        {
            if (!_isDeaf || msg.MessageType != ServerMessageType.Vessel) return true;
            Held.Enqueue(msg);
            return false;
        }
    }
}
