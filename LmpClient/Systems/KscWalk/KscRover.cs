using HarmonyLib;
using LmpClient.Localization;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SafetyBubble;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;
using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LmpClient.Systems.KscWalk
{
    /// <summary>
    /// Puts KSP's own rover beside our kerbal at the space center, one per player, and takes it back when nobody uses it.
    /// See docs/design/ready-rover.md.
    /// </summary>
    internal static class KscRover
    {
        private const string Craft = "Ships/SPH/Prospector Rover.craft";
        private const float MetersAway = 8;
        /// <summary>The space the rover needs. It is less than 3 m long.</summary>
        private const float FreeRadius = 2;
        private const int Parts = 1 << 0, Scenery = 1 << 15, Kerbals = 1 << 17;

        /// <summary>KSP makes a vessel out of a craft this way, but its public method also makes it the active vessel.</summary>
        private static readonly Func<ShipConstruct, string, string, string, Game, VesselCrewManifest, bool, bool, bool, bool, Orbit, bool, bool, Vessel> Assemble =
            AccessTools.MethodDelegate<Func<ShipConstruct, string, string, string, Game, VesselCrewManifest, bool, bool, bool, bool, Orbit, bool, bool, Vessel>>(
                AccessTools.GetDeclaredMethods(typeof(ShipConstruction)).Single(m => m.Name == "AssembleForLaunch" && m.ReturnType == typeof(Vessel)));

        /// <summary>
        /// Where agencies pay for their designs a craft has to go through the editor.
        /// </summary>
        public static bool Available
        {
            get
            {
                var kerbal = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
                return kerbal && kerbal.isEVA && kerbal.Landed && !VesselCommon.IsSpectating && !ToolingClient.Enabled && KscWalkSystem.IsNearLaunchPad(kerbal);
            }
        }

        public static void Bring()
        {
            if (!Available) return;

            var old = OurRover();
            if (old && IsUsed(old))
            {
                Tell(LocalizationContainer.ScreenText.RoverInUse);
                return;
            }

            var kerbal = FlightGlobals.ActiveVessel;
            if (!TryFindRoom(kerbal, out var place, out var direction, out var tooClose))
            {
                Tell(tooClose ? LocalizationContainer.ScreenText.RoverTooClose : LocalizationContainer.ScreenText.NoRoomForRover);
                return;
            }

            var ship = new ShipConstruct();
            var file = ConfigNode.Load(KSPUtil.ApplicationRootPath + Craft);
            if (file == null || !ship.LoadShip(file))
            {
                Tell(LocalizationContainer.ScreenText.RoverIsMissing);
                return;
            }

            var price = ship.GetShipCosts(out _, out _);
            if (Funding.Instance && !Funding.CanAfford(price))
            {
                foreach (var part in ship.parts) Object.Destroy(part.gameObject);
                Tell(string.Format(LocalizationContainer.ScreenText.RoverCosts, price));
                return;
            }

            // Nothing can go wrong from here on, so the player does not end up without any rover.
            if (old) TakeAway(old);
            if (Funding.Instance) Funding.Instance.AddFunds(-price, TransactionReasons.VesselRollout);

            var spot = new GameObject("LMP rover").transform;
            spot.position = place;
            spot.rotation = Quaternion.LookRotation(direction, kerbal.upAxis);
            ShipConstruction.PutShipToGround(ship, spot);
            Object.Destroy(spot.gameObject);

            var rover = Assemble(ship, "", "", HighLogic.CurrentGame.flagURL, HighLogic.CurrentGame, new VesselCrewManifest(), true, false, true, false, null, false, false);
            rover.vesselName = string.Format(LocalizationContainer.ScreenText.RoverOf, SettingsSystem.CurrentSettings.PlayerName);
            rover.vesselType = VesselType.Rover;
            SettingsSystem.CurrentSettings.RoverVessel = rover.id;
            SettingsSystem.SaveSettings();

            LockSystem.Singleton.AcquireUpdateLock(rover.id, true);
            LockSystem.Singleton.AcquireUnloadedUpdateLock(rover.id, true);
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(rover, true, "Rover at the space center");
        }

        public static void TakeAwayIfUnused()
        {
            var rover = OurRover();
            if (rover && !IsUsed(rover)) TakeAway(rover);
        }

        /// <summary>
        /// Or null. It stays with the agency when the player goes to another one.
        /// </summary>
        private static Vessel OurRover()
        {
            var rover = FlightGlobals.FindVessel(SettingsSystem.CurrentSettings.RoverVessel);
            return rover && (!AgencySystem.OwnershipEnabled || AgencySystem.Singleton.CanControlVessel(rover.id)) ? rover : null;
        }

        private static bool IsUsed(Vessel rover) => rover.GetVesselCrew().Count > 0 || LockSystem.LockQuery.ControlLockExists(rover.id);

        /// <summary>
        /// KSP pays the price back.
        /// </summary>
        private static void TakeAway(Vessel rover) =>
            ShipConstruction.RecoverVesselFromFlight(rover.loaded ? rover.BackupVessel() : rover.protoVessel, HighLogic.CurrentGame.flightState, true);

        /// <summary>
        /// In front of the kerbal, or else beside or behind it. Not in the safety bubble: the other games do not load a craft there.
        /// </summary>
        private static bool TryFindRoom(Vessel kerbal, out Vector3 place, out Vector3 direction, out bool tooClose)
        {
            tooClose = false;
            var up = (Vector3)kerbal.upAxis;
            var ahead = Vector3.ProjectOnPlane(kerbal.transform.forward, up).normalized;
            foreach (var angle in new[] { 0, 90, -90, 180 })
            {
                direction = Quaternion.AngleAxis(angle, up) * ahead;
                if (!Physics.Raycast(kerbal.transform.position + direction * MetersAway + up * 10, -up, out var ground, 20, Scenery)) continue;
                place = ground.point;
                if (IsInSafetyBubble(place, up, kerbal.mainBody))
                {
                    tooClose = true;
                    continue;
                }

                if (Vector3.Angle(ground.normal, up) < 15 && !Physics.CheckSphere(place + up * (FreeRadius + 0.3f), FreeRadius, Parts | Scenery | Kerbals)) return true;
            }

            place = direction = Vector3.zero;
            return false;
        }

        private static bool IsInSafetyBubble(Vector3 place, Vector3 up, CelestialBody body)
        {
            var side = Vector3.ProjectOnPlane(Vector3.right, up).normalized * FreeRadius;
            return new[] { 0, 90, 180, 270 }.Any(angle => SafetyBubbleSystem.Singleton.IsInSafetyBubble(place + Quaternion.AngleAxis(angle, up) * side, body));
        }

        private static void Tell(string text) => LunaScreenMsg.PostScreenMessage(text, 5, ScreenMessageStyle.UPPER_CENTER);
    }
}
