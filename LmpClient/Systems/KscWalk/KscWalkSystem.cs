using LmpClient.Base;
using LmpClient.Systems.Agency;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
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

        /// <summary>With tooling the server only accepts vessels that were paid for in the editor.</summary>
        public bool Available => Enabled && _kerbal == null && HighLogic.LoadedScene == GameScenes.SPACECENTER && !ToolingClient.Enabled;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, StartWhenKerbalIsOurs));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            _kerbal = null;
        }

        /// <summary>
        /// Asks the server for a kerbal. The walk starts when the server confirms that nobody else uses it.
        /// </summary>
        public void StartWalk()
        {
            if (!Available) return;
            _taken.Clear();
            AskForNextKerbal();
        }

        /// <summary>
        /// The kerbal of the last walk goes first, also when it still stands outside, or every walk would leave one behind.
        /// </summary>
        private void AskForNextKerbal()
        {
            var own = SettingsSystem.CurrentSettings.WalkingKerbal;
            var outside = _taken.Contains(own) ? null : Outside(own);
            _kerbal = outside ? own : KerbalsAtHome().Where(k => !_taken.Contains(k) && !IsUsedByOther(k)).OrderByDescending(k => k == own).FirstOrDefault();
            if (_kerbal == null)
            {
                LunaScreenMsg.PostScreenMessage("Every kerbal is in use. Hire one in the Astronaut Complex.", 5, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            _askedAt = Time.realtimeSinceStartup;
            // Whoever is near a kerbal that stands around has its kerbal lock. Only the control lock says that it is in use.
            if (outside) LockSystem.Singleton.AcquireControlLock(outside.id);
            else LockSystem.Singleton.AcquireKerbalLock(_kerbal);
        }

        private void StartWhenKerbalIsOurs()
        {
            if (_kerbal == null) return;

            var kerbal = _kerbal;
            var outside = Outside(kerbal, true);
            var owner = outside ? LockSystem.LockQuery.GetControlLockOwner(outside.id) : LockSystem.LockQuery.GetKerbalLockOwner(kerbal);
            if (owner == SettingsSystem.CurrentSettings.PlayerName)
            {
                _kerbal = null;
                if (HighLogic.LoadedScene == GameScenes.SPACECENTER) Walk(kerbal, outside);
            }
            else if (!string.IsNullOrEmpty(owner))
            {
                _taken.Add(kerbal);
                AskForNextKerbal();
            }
            else if (Time.realtimeSinceStartup - _askedAt > SecondsToGetKerbal)
            {
                _kerbal = null;
                LunaScreenMsg.PostScreenMessage("The server did not answer. Try again.", 5, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        private static bool IsUsedByOther(string kerbal) => LockSystem.LockQuery.KerbalLockExists(kerbal) &&
            !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal, SettingsSystem.CurrentSettings.PlayerName);

        /// <summary>
        /// The kerbal as it stands around the space center, or null. Without <paramref name="alsoInUse"/> only when nobody moves it.
        /// </summary>
        private static Vessel Outside(string kerbal, bool alsoInUse = false) => FlightGlobals.Vessels.FirstOrDefault(v => v && v.isEVA
            && v.vesselName == kerbal && v.LandedOrSplashed && v.mainBody == FlightGlobals.GetHomeBody()
            && (alsoInUse || !LockSystem.LockQuery.ControlLockExists(v.id))
            && (!AgencySystem.OwnershipEnabled || AgencySystem.Singleton.CanControlVessel(v.id))
            && Vector3d.Distance(v.GetWorldPos3D(), LaunchPad().Position) < ReachMeters);

        private static IEnumerable<string> KerbalsAtHome()
        {
            var aboard = new HashSet<string>(FlightGlobals.Vessels.Where(v => v).SelectMany(v => v.GetVesselCrew()).Where(c => c != null).Select(c => c.name));
            return HighLogic.CurrentGame.CrewRoster.Crew
                .Where(c => c.rosterStatus == ProtoCrewMember.RosterStatus.Available && !c.inactive && !aboard.Contains(c.name)).Select(c => c.name);
        }

        private static void Walk(string kerbal, Vessel outside)
        {
            SettingsSystem.CurrentSettings.WalkingKerbal = kerbal;
            SettingsSystem.SaveSettings();

            var vessel = outside ? outside : PutOnFoot(HighLogic.CurrentGame.CrewRoster[kerbal]);
            GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
            FlightDriver.StartAndFocusVessel("persistent", FlightGlobals.Vessels.IndexOf(vessel));
        }

        /// <summary>
        /// Creates the kerbal on the road that leads to the launch pad.
        /// </summary>
        private static Vessel PutOnFoot(ProtoCrewMember kerbal)
        {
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

            kerbal.rosterStatus = ProtoCrewMember.RosterStatus.Assigned;
            return HighLogic.CurrentGame.AddVessel(node).vesselRef;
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
