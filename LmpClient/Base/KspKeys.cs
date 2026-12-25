using LmpClient.Systems.Aboard;
using LmpClient.VesselUtilities;
using LmpCommon.Keys;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// The keys that the player chose in KSP, and those of FreeIva
    /// </summary>
    public static class KspKeys
    {
        private static readonly FieldInfo[] Bindings = typeof(GameSettings).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == typeof(KeyBinding)).ToArray();

        private static bool IsInCabin => HighLogic.LoadedSceneIsFlight && CameraManager.Instance != null &&
                                         (CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA ||
                                          CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.Internal);

        private static KeyMoment Now
        {
            get
            {
                var vessel = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
                return new KeyMoment
                {
                    InEditor = HighLogic.LoadedSceneIsEditor,
                    InFlight = HighLogic.LoadedSceneIsFlight,
                    OnFoot = vessel && vessel.isEVA,
                    WithRcs = vessel && !VesselCommon.IsSpectating && vessel.ActionGroups[KSPActionGroup.RCS]
                };
            }
        }

        /// <summary>
        /// Whether the key does something else right now
        /// </summary>
        public static bool AreUsing(KeyCode key)
        {
            var now = Now;
            return Bindings.Any(field => field.GetValue(null) is KeyBinding binding && (binding.primary.code == key || binding.secondary.code == key) && KeyUse.Works(field.Name, now)) ||
                   IsInCabin && AboardSystem.Walker != null && AboardSystem.Walker.Uses(key);
        }
    }
}
