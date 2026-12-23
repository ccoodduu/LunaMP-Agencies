using System.Collections.Concurrent;
using HarmonyLib;
using LmpClient.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Interface;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// deaf &lt;seconds&gt;: everything about vessels arrives only after that, in the same order. deaf 0 ends it. So a scenario can do something
    /// before this game hears what another player did.
    /// </summary>
    [HarmonyPatch(typeof(NetworkReceiver), "QueueMessageToSystem")]
    internal static class SlowNews
    {
        private static readonly ConcurrentQueue<IServerMessageBase> Held = new ConcurrentQueue<IServerMessageBase>();
        private static volatile bool _isDeaf;
        private static float _until;

        public static object Deaf(string[] args)
        {
            _until = Time.realtimeSinceStartup + float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
            _isDeaf = true;
            return null;
        }

        public static void Update()
        {
            if (!_isDeaf || Time.realtimeSinceStartup < _until) return;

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
