using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace LmpTestHarness
{
    [HarmonyPatch(typeof(KerbalEVA), "OnCollisionEnter")]
    internal static class Touches
    {
        private static void Postfix(KerbalEVA __instance, Collision c, Vector3 ___lastCollisionNormal, Vector3 ___fUp)
        {
            if (__instance.vessel != FlightGlobals.ActiveVessel || __instance.vessel.packed) return;
            var t = c.collider.transform; var path = t.name;
            for (var i = 0; i < 3 && t.parent; i++) { t = t.parent; path = t.name + "/" + path; }
            Debug.Log($"[Touch] {Time.fixedTime:F2} {__instance.fsm.currentStateName} layer {c.gameObject.layer} {path} by {c.contacts[0].thisCollider.name} " +
                $"n {string.Join(" ", c.contacts.Select(p => Vector3.Dot(p.normal, ___fUp).ToString("F2")).ToArray())} last {Vector3.Dot(___fUp, ___lastCollisionNormal):F2} v {c.relativeVelocity.magnitude:F2}");
        }
    }
}
