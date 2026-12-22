using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Drives FreeIva through reflection, so the harness also loads without it: unbuckle, walk &lt;seconds&gt;, sit &lt;part&gt; &lt;seat&gt;, state.
    /// </summary>
    internal static class FreeIvaCommands
    {
        private static float _walkUntil;
        private static bool _patched;

        public static object Run(string[] args)
        {
            var addon = AccessTools.TypeByName("FreeIva.KerbalIvaAddon") ?? throw new InvalidOperationException("FreeIva is not installed");
            var instance = AccessTools.Property(addon, "Instance").GetValue(null, null);
            switch (args[0])
            {
                case "unbuckle":
                    AccessTools.Method(addon, "Unbuckle").Invoke(instance, new object[] { true });
                    break;
                case "walk":
                    PatchInput(addon);
                    _walkUntil = Time.unscaledTime + float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "sit":
                    var seat = FlightGlobals.ActiveVessel.parts.Find(p => p.flightID == uint.Parse(args[1])).internalModel.seats[int.Parse(args[2])];
                    AccessTools.Field(addon, "TargetedSeat").SetValue(instance, seat);
                    AccessTools.Method(addon, "Buckle").Invoke(instance, null);
                    break;
            }

            var part = AccessTools.Property(AccessTools.TypeByName("FreeIva.FreeIva"), "CurrentPart").GetValue(null, null) as Part;
            var body = (Component)AccessTools.Field(addon, "KerbalIva").GetValue(instance);
            var local = part?.internalModel == null ? Vector3.zero : part.internalModel.transform.InverseTransformPoint(body.transform.position);
            return new Dictionary<string, object>
            {
                ["buckled"] = AccessTools.Field(addon, "buckled").GetValue(instance),
                ["part"] = part?.partInfo.name,
                ["position"] = new[] { local.x, local.y, local.z },
            };
        }

        private static void PatchInput(Type addon)
        {
            if (_patched) return;
            new HarmonyLib.Harmony("LmpTestHarness.FreeIva").Patch(AccessTools.Method(addon, "GetKeyInputAxis"),
                postfix: new HarmonyMethod(typeof(FreeIvaCommands), nameof(WalkForward)));
            _patched = true;
        }

        private static void WalkForward(KeyCode positive, ref float __result)
        {
            if (Time.unscaledTime < _walkUntil && positive == KeyCode.W) __result = 1f;
        }
    }
}
