using HarmonyLib;
using LmpClient.Extensions;
using LmpCommon.Enums;
using System;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// This harmony patch is intended to skip the destruction of a building 
    /// if the vessel that crashes against it is controlled/updated by another player
    /// The buildings of Kerbal Konstructs stay whole. Nobody can click them at the space center to repair them, and their launch site would
    /// be closed for good. It names them after an id of its own.
    /// </summary>
    [HarmonyPatch(typeof(DestructibleBuilding))]
    [HarmonyPatch("OnCollisionEnter")]
    public class DestructibleBuilding_OnCollisionEnter
    {
        [HarmonyPrefix]
        private static bool PrefixOnCollisionEnter(DestructibleBuilding __instance, Collision c)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;
            if (Guid.TryParse(__instance.id?.Split('_')[0], out _)) return false;

            var crashingVessel = c.gameObject.GetComponentUpwards<Part>()?.vessel;
            if (crashingVessel != null)
            {
                return !crashingVessel.IsImmortal();
            }

            return true;
        }
    }
}
