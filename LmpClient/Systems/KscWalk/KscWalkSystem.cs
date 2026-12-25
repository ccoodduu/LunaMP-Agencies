using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.Agency;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace LmpClient.Systems.KscWalk
{
    /// <summary>
    /// Puts one of our kerbals on foot at the space center, without a rocket. The kerbal is an ordinary vessel on EVA, so the
    /// other players receive it when the flight starts, like any launch.
    /// </summary>
    public class KscWalkSystem : System<KscWalkSystem>
    {
        private const double MetersFromLaunchPad = 120;
        private const double ReachMeters = 5000;
        private const float SecondsToGetKerbal = 5;

        /// <summary>Kerbals that another player was faster to get since the button was pressed.</summary>
        private readonly HashSet<string> _taken = new HashSet<string>();
        private string _kerbal;
        private float _askedAt;

        public override string SystemName { get; } = nameof(KscWalkSystem);

        public bool Available => Enabled && _kerbal == null && HighLogic.LoadedScene == GameScenes.SPACECENTER;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, StartWhenKerbalIsOurs));
            SetupRoutine(new RoutineDefinition(2000, RoutineExecution.Update, TakeRoverAway));
            GameEvents.onFlightReady.Add(SendWalkingKerbal);
            ToolingClient.KerbalRefused = reason => LunaScreenMsg.PostScreenMessage(string.Format(LocalizationContainer.ScreenText.KerbalNotSeen, reason), 15, ScreenMessageStyle.UPPER_CENTER);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onFlightReady.Remove(SendWalkingKerbal);
            ToolingClient.KerbalRefused = null;
            _kerbal = null;
        }

        /// <summary>
        /// Goes on with the kerbal of the last walk if it still stands outside, or every walk would leave one behind. A new one
        /// starts when the server confirms that nobody else uses it.
        /// </summary>
        public void StartWalk()
        {
            if (!Available) return;

            var outside = OwnKerbalOutside();
            if (outside)
            {
                Fly(outside);
                return;
            }

            _taken.Clear();
            AskForNextKerbal();
        }

        private void AskForNextKerbal()
        {
            _kerbal = KerbalsAtHome().Where(k => !_taken.Contains(k) && !IsUsedByOther(k))
                .OrderByDescending(k => k == SettingsSystem.CurrentSettings.WalkingKerbal).FirstOrDefault();
            if (_kerbal == null)
            {
                LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.EveryKerbalInUse, 5, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            _askedAt = Time.realtimeSinceStartup;
            LockSystem.Singleton.AcquireKerbalLock(_kerbal);
        }

        private void StartWhenKerbalIsOurs()
        {
            if (_kerbal == null) return;

            var kerbal = _kerbal;
            if (LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal, SettingsSystem.CurrentSettings.PlayerName))
            {
                if (HighLogic.LoadedScene != GameScenes.SPACECENTER)
                {
                    GiveUp();
                    return;
                }

                _kerbal = null;
                // Players of other agencies do not know the kerbal yet, and KSP cannot load a kerbal on EVA that is not in its roster.
                KerbalSystem.Singleton.MessageSender.SendKerbal(HighLogic.CurrentGame.CrewRoster[kerbal]);
                var vessel = PutOnFoot(HighLogic.CurrentGame.CrewRoster[kerbal]);
                SettingsSystem.CurrentSettings.WalkingKerbal = kerbal;
                SettingsSystem.CurrentSettings.WalkingVessel = vessel.id;
                SettingsSystem.SaveSettings();
                Fly(vessel);
            }
            else if (IsUsedByOther(kerbal))
            {
                _taken.Add(kerbal);
                AskForNextKerbal();
            }
            else if (Time.realtimeSinceStartup - _askedAt > SecondsToGetKerbal)
            {
                GiveUp();
                LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.NoKerbalFromServer, 5, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        private void GiveUp()
        {
            LockSystem.Singleton.ReleaseKerbalLock(_kerbal, 0);
            _kerbal = null;
        }

        /// <summary>
        /// The other players hear that the kerbal is outside together with the vessel. If they heard it before and this game
        /// crashed, KSP would call the kerbal missing everywhere.
        /// </summary>
        private void SendWalkingKerbal() // KSP events do not take a static method
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (vessel && vessel.id == SettingsSystem.CurrentSettings.WalkingVessel)
                KerbalSystem.Singleton.MessageSender.SendKerbal(vessel.GetVesselCrew().FirstOrDefault());
        }

        /// <summary>
        /// Not from a player who only comes through the space center on the way back into an earlier universe.
        /// </summary>
        private static void TakeRoverAway()
        {
            if (HighLogic.LoadedScene == GameScenes.SPACECENTER && !QuicksaveSystem.Singleton.Homecoming.UnderWay) KscRover.TakeAwayIfUnused();
        }

        private static bool IsUsedByOther(string kerbal) => LockSystem.LockQuery.KerbalLockExists(kerbal) &&
            !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal, SettingsSystem.CurrentSettings.PlayerName);

        /// <summary>
        /// Or null. Whoever is near a kerbal that stands around has its kerbal lock, so only the control lock says that it is in use.
        /// </summary>
        private static Vessel OwnKerbalOutside() => FlightGlobals.Vessels.FirstOrDefault(v => v && v.isEVA
            && v.id == SettingsSystem.CurrentSettings.WalkingVessel && v.LandedOrSplashed
            && IsNearLaunchPad(v)
            && !LockSystem.LockQuery.ControlLockExists(v.id)
            && (!AgencySystem.OwnershipEnabled || AgencySystem.Singleton.CanControlVessel(v.id)));

        /// <summary>
        /// The kerbal with whom this player walks around, or null. Where agencies pay for their designs it is a paid vessel and stays outside, and so it
        /// does while the player is a passenger: then the others do not hear from this game that it went home.
        /// </summary>
        internal static Vessel KerbalOutside()
        {
            if (ToolingClient.Enabled || VesselCommon.IsSpectating) return null;
            var active = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            var vessel = active && active.isEVA && active.LandedOrSplashed && IsNearLaunchPad(active) ? active : OwnKerbalOutside();
            return vessel ? vessel : null;
        }

        /// <summary>
        /// The kerbal goes home from its walk like a recovered one, but at once. Nothing happens when it is not outside.
        /// </summary>
        internal static void TakeHome(string kerbal)
        {
            var vessel = kerbal == null ? null : KerbalOutside();
            if (vessel == null || vessel.GetVesselCrew().All(k => k.name != kerbal)) return;

            // Whoever is near a kerbal that stands around has its lock.
            LockSystem.Singleton.AcquireKerbalLock(kerbal, true, true);
            if (vessel == FlightGlobals.ActiveVessel)
            {
                // KSP does not remove a vessel that is flown. The next scene only has what is in this list.
                vessel.protoVessel = vessel.BackupVessel();
                GameEvents.onVesselRecovered.Fire(vessel.protoVessel, true);
                FlightGlobals.RemoveVessel(vessel);
            }
            else
            {
                ShipConstruction.RecoverVesselFromFlight(vessel.loaded ? vessel.BackupVessel() : vessel.protoVessel, HighLogic.CurrentGame.flightState, true);
            }

            LockSystem.Singleton.ReleaseKerbalLock(kerbal, 0);
        }

        internal static bool IsNearLaunchPad(Vessel vessel) => vessel.mainBody == FlightGlobals.GetHomeBody()
            && Vector3d.Distance(vessel.GetWorldPos3D(), LaunchPad().Position) < ReachMeters;

        internal static IEnumerable<string> KerbalsAtHome()
        {
            var aboard = new HashSet<string>(FlightGlobals.Vessels.Where(v => v).SelectMany(v => v.GetVesselCrew()).Where(c => c != null).Select(c => c.name));
            return HighLogic.CurrentGame.CrewRoster.Crew
                .Where(c => c.rosterStatus == ProtoCrewMember.RosterStatus.Available && !c.inactive && !aboard.Contains(c.name)).Select(c => c.name);
        }

        private static void Fly(Vessel vessel)
        {
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            FlightDriver.StartAndFocusVessel("persistent", FlightGlobals.Vessels.IndexOf(vessel));
        }

        /// <summary>
        /// Creates the kerbal on the road that leads to the launch pad.
        /// </summary>
        private static Vessel PutOnFoot(ProtoCrewMember kerbal)
        {
            // Without this it could carry parts that the agency has to pay for, and the server would refuse it.
            if (ToolingClient.Enabled) kerbal.SetDefaultInventory();

            var body = FlightGlobals.GetHomeBody();
            var pad = LaunchPad();
            var degreesPerMeter = 180 / (Math.PI * body.Radius);
            var latitude = pad.Latitude + Random.Range(-5f, 5f) * degreesPerMeter;
            var longitude = pad.Longitude - (MetersFromLaunchPad + Random.Range(-5f, 5f)) * degreesPerMeter;
            var altitude = GroundAltitude(body, latitude, longitude, pad.Altitude) + 0.5;

            var position = body.GetRelSurfacePosition(latitude, longitude, altitude);
            var orbit = new Orbit();
            orbit.UpdateFromStateVectors(position.xzy, body.getRFrmVel(position + body.position).xzy, body, Planetarium.GetUniversalTime());

            var part = ProtoVessel.CreatePartNode(kerbal.GetKerbalEVAPartName(), ShipConstruction.GetUniqueFlightID(HighLogic.CurrentGame.flightState), kerbal);
            part.SetValue("flag", HighLogic.CurrentGame.flagURL, true);
            var node = ProtoVessel.CreateVesselNode(kerbal.name, VesselType.EVA, orbit, 0, new[] { part });

            Vector3 up = body.GetSurfaceNVector(latitude, longitude);
            Vector3 towardsPad = Vector3.ProjectOnPlane(pad.Position - body.GetWorldSurfacePosition(latitude, longitude, altitude), up);
            var rotation = Quaternion.Inverse(body.bodyTransform.rotation) * Quaternion.LookRotation(towardsPad, up);
            node.SetValue("sit", Vessel.Situations.LANDED.ToString());
            node.SetValue("landed", "True");
            node.SetValue("lat", latitude);
            node.SetValue("lon", longitude);
            node.SetValue("alt", altitude);
            node.SetValue("rot", KSPUtil.WriteQuaternion(rotation));
            node.SetValue("nrm", KSPUtil.WriteVector(Vector3.up));

            KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Assigned);
            var vessel = HighLogic.CurrentGame.AddVessel(node);
            ToolingClient.BindWalker(vessel, kerbal.name);
            return vessel.vesselRef;
        }

        /// <summary>
        /// The road is a building, which the height of the terrain does not know.
        /// </summary>
        private static double GroundAltitude(CelestialBody body, double latitude, double longitude, double padAltitude)
        {
            const int scenery = 1 << 15;
            var above = body.GetWorldSurfacePosition(latitude, longitude, padAltitude + 100);
            var down = -(Vector3)body.GetSurfaceNVector(latitude, longitude);
            return Physics.Raycast(above, down, out var ground, 200, scenery)
                ? FlightGlobals.getAltitudeAtPos((Vector3d)ground.point, body)
                : body.TerrainAltitude(latitude, longitude, true);
        }

        private static (double Latitude, double Longitude, double Altitude, Vector3d Position) LaunchPad()
        {
            var body = FlightGlobals.GetHomeBody();
            PSystemSetup.Instance.GetSpaceCenterFacility("LaunchPad").GetSpawnPoint("LaunchPad")
                .GetSpawnPointLatLonAlt(out var latitude, out var longitude, out var altitude);
            return (latitude, longitude, altitude, body.GetWorldSurfacePosition(latitude, longitude, altitude));
        }
    }
}
