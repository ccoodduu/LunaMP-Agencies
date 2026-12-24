using HarmonyLib;
using LmpClient;
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace LmpFreeIva
{
    /// <summary>
    /// The way through a hatch that leads outside. FreeIva puts the kerbal at the right place on each side. Here the picture goes along,
    /// and the kerbal keeps moving. See docs/design/hatch.md
    /// </summary>
    internal static class Passage
    {
        private const float SecondsIn = 0.5f;
        private const float SecondsOut = 0.7f;
        private const float SecondsBack = 0.3f;

        /// <summary>
        /// From KSP's airlock, which is outside of the hull, to the place behind the hatch where FreeIva puts the eyes
        /// </summary>
        private const float DepthOfHatch = 0.6f;

        /// <summary>
        /// How long KSP may need until the kerbal outside is ready
        /// </summary>
        private const float LongestWait = 3f;

        private const float SpeedInside = 0.7f;
        private const float DistanceOutside = 4f;

        private static readonly Type Main = FreeIvaWalker.Find("FreeIva.FreeIva");
        private static readonly MethodInfo Board = FreeIvaWalker.Need(AccessTools.Method(Main, "BoardPartFromAirlock"), "BoardPartFromAirlock");
        private static readonly MethodInfo StandAtHatch = FreeIvaWalker.Need(AccessTools.Method(Main, "PostBoardCoroutine"), "PostBoardCoroutine");
        private static readonly FieldInfo Airlock = FreeIvaWalker.Need(AccessTools.Field(typeof(KerbalEVA), "currentAirlockTrigger"), "currentAirlockTrigger");
        private static readonly FieldInfo AirlockPart = FreeIvaWalker.Need(AccessTools.Field(typeof(KerbalEVA), "currentAirlockPart"), "currentAirlockPart");

        /// <summary>
        /// This mod shows the view through the eyes of the kerbal outside too, so there is no way for the camera.
        /// </summary>
        private static readonly bool EyesOutside = AccessTools.TypeByName("FirstPerson.FirstPersonEVA") != null;

        private static readonly FieldInfo BoardingMode = FreeIvaWalker.Need(AccessTools.Field(FreeIvaWalker.Find("FreeIva.Settings"), "BoardingMode"), "BoardingMode");

        /// <summary>
        /// The player can set FreeIva to stay outside with KSP's camera after boarding
        /// </summary>
        private static bool GoesInside => BoardingMode.GetValue(null).ToString() == "Always";

        private static FreeIvaWalker _walker;

        /// <summary>
        /// The camera is there, so FreeIva may board now
        /// </summary>
        private static bool _isAtHatch;

        /// <summary>
        /// KSP took the kerbal aboard in the call that goes on now
        /// </summary>
        private static bool _isAboard;

        public static void Patch(FreeIvaWalker walker)
        {
            _walker = walker;
            CameraPath.Setup();
            var harmony = new Harmony("LunaMultiplayer.FreeIva");
            harmony.Patch(Board, new HarmonyMethod(typeof(Passage), nameof(PrefixBoard)), finalizer: new HarmonyMethod(typeof(Passage), nameof(FinalizerBoard)));
            harmony.Patch(StandAtHatch, postfix: new HarmonyMethod(typeof(Passage), nameof(PostfixStandAtHatch)));
            // KSP's events do not take static methods.
            GameEvents.onCrewOnEva.Add(kerbal => GoOut(walker, kerbal));
        }

        #region In

        private static bool PrefixBoard(KerbalEVA __0, bool __1)
        {
            if (GoesInside && !EyesOutside && !_isAtHatch && CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.Flight &&
                Airlock.GetValue(__0) is Collider airlock && airlock != null)
            {
                // KSP asks for the state after this event also when nothing happens yet.
                __0.On_boardPart.GoToStateOnEvent = __0.fsm.CurrentState;
                if (!CameraPath.IsActive) MainSystem.Singleton.StartCoroutine(GoIn(__0, __1, airlock.transform));
                return false;
            }

            _isAtHatch = false;
            _walker.IsComingIn = true;
            return true;
        }

        private static IEnumerator GoIn(KerbalEVA kerbal, bool check, Transform airlock)
        {
            var part = (Part)AirlockPart.GetValue(kerbal);
            CameraPath.Begin(part, airlock.position + airlock.forward * DepthOfHatch, Quaternion.LookRotation(airlock.forward, airlock.up), false);
            CameraPath.ToThePart(SecondsIn);
            while (CameraPath.IsActive && !CameraPath.IsThere) yield return null;

            _isAtHatch = kerbal != null && kerbal.vessel == FlightGlobals.ActiveVessel && (Collider)Airlock.GetValue(kerbal) is Collider now && now != null && now.transform == airlock;
            if (_isAtHatch) Board.Invoke(null, new object[] { kerbal, check });
            else CameraPath.ToTheCamera(SecondsBack);
        }

        private static void PostfixStandAtHatch(ref IEnumerator __result) => __result = ComeIn(__result);

        private static IEnumerator ComeIn(IEnumerator freeIva)
        {
            _isAboard = true;
            try
            {
                while (freeIva.MoveNext()) yield return freeIva.Current;
                _walker.FloatOn(SpeedInside);
            }
            finally
            {
                _walker.IsComingIn = false;
                // Only when the kerbal did not get inside. The view from inside ends the way of the camera.
                CameraPath.ToTheCamera(SecondsBack);
            }
        }

        /// <summary>
        /// KSP can refuse, or ask first what to do with experiments. Then the kerbal is still outside. Harmony also calls this when the
        /// prefix said no
        /// </summary>
        private static void FinalizerBoard()
        {
            if (_walker.IsComingIn && !_isAboard)
            {
                _walker.IsComingIn = false;
                CameraPath.ToTheCamera(SecondsBack);
            }

            _isAboard = false;
        }

        #endregion

        #region Out

        private static void GoOut(FreeIvaWalker walker, GameEvents.FromToAction<Part, Part> kerbal)
        {
            if (EyesOutside || kerbal.from == null || CameraManager.Instance.currentCameraMode != CameraManager.CameraMode.IVA ||
                !walker.TryGetFeet(out _, out _, out _, out _)) return;

            var eyes = InternalCamera.Instance.transform;
            CameraPath.Begin(kerbal.from, InternalSpace.InternalToWorld(eyes.position), InternalSpace.InternalToWorld(eyes.rotation), true);
            MainSystem.Singleton.StartCoroutine(StepBack(kerbal.to));
        }

        private static IEnumerator StepBack(Part kerbal)
        {
            var latest = Time.realtimeSinceStartup + LongestWait;
            while (kerbal != null && FlightGlobals.ActiveVessel != kerbal.vessel && Time.realtimeSinceStartup < latest) yield return null;

            if (kerbal != null && FlightGlobals.ActiveVessel == kerbal.vessel)
            {
                // The kerbal looks at the hull. Behind it and beside it, the camera is neither in the hull nor turns around completely.
                var body = kerbal.transform;
                var camera = FlightCamera.fetch;
                camera.SetCamCoordsFromPosition(body.position + (body.right * 2 - body.forward + body.up * 0.5f).normalized * DistanceOutside);
                camera.SetDistanceImmediate(DistanceOutside);
            }

            CameraPath.ToTheCamera(SecondsOut);
        }

        #endregion
    }
}
