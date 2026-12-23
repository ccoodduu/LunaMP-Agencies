using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.Lock;
using LmpClient.Systems.VesselProtoSys;
using LmpCommon.Aboard;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Several players aboard one vessel.
    /// </summary>
    internal static class AboardCommands
    {
        /// <summary>
        /// KSP only puts a crew in the first part.
        /// </summary>
        public static void FillSeats(VesselCrewManifest manifest, int crew)
        {
            var available = HighLogic.CurrentGame.CrewRoster.Crew.Where(k => k.rosterStatus == ProtoCrewMember.RosterStatus.Available).ToList();
            foreach (var part in manifest.PartManifests)
                for (var seat = 0; seat < part.GetPartCrew().Length && manifest.CrewCount < crew; seat++)
                {
                    if (part.GetPartCrew()[seat] != null) continue;
                    var next = available.FirstOrDefault(k => !manifest.Contains(k));
                    if (next != null) part.AddCrewToSeat(next, seat);
                }

            if (manifest.CrewCount < crew) throw new InvalidOperationException($"Only {manifest.CrewCount} kerbals can come");
        }

        /// <summary>
        /// Every kerbal aboard: who it is, its seat, and where its body really is, relative to the interior of its part.
        /// </summary>
        public static object Aboard()
        {
            var own = AboardSystem.Singleton.OwnKerbal;
            var walking = AboardSystem.TryGetFeet(out var part, out var posture, out var feet, out var rotation);
            return new Dictionary<string, object>
            {
                ["own"] = own,
                ["others"] = AboardSystem.Singleton.Others.Values.ToDictionary(o => o.PlayerName, o => o.KerbalName),
                ["camera"] = CameraManager.Instance.currentCameraMode == CameraManager.CameraMode.IVA
                    ? CameraManager.Instance.IVACameraActiveKerbal?.crewMemberName : null,
                ["pilot"] = AboardSystem.Singleton.Pilot,
                ["feet"] = walking ? Place(part, part.internalModel.transform.TransformPoint(feet), part.internalModel.transform.rotation * rotation) : null,
                ["eyes"] = walking ? Place(part, InternalCamera.Instance.transform.position, InternalCamera.Instance.transform.rotation) : null,
                ["posture"] = posture.ToString(),
                ["free"] = FlightGlobals.ActiveVessel.parts.Where(p => p.internalModel != null && p.protoModuleCrew.Count < p.CrewCapacity)
                    .SelectMany(p => p.internalModel.seats.Where(s => !s.taken).Select(s => new object[] { p.flightID, p.internalModel.seats.IndexOf(s) })).ToList(),
                ["crew"] = FlightGlobals.ActiveVessel.parts.SelectMany(p => p.protoModuleCrew.Select(k => new { Part = p, Kerbal = k }))
                    .ToDictionary(c => c.Kerbal.name, c => Describe(c.Part, c.Kerbal)),
            };
        }

        /// <summary>
        /// The camera key while the player looks inside.
        /// </summary>
        public static object NextKerbal()
        {
            CameraManager.Instance.NextCameraIVA();
            return null;
        }

        /// <summary>
        /// Puts the kerbal on EVA in front of the hatch of another vessel. Boarding from far away breaks the camera of KSP.
        /// </summary>
        public static object ToHatch(string[] args)
        {
            var hatch = PartToBoard(args[0]).airlock;
            FlightGlobals.ActiveVessel.SetPosition(hatch.position + hatch.forward * 1.5f);
            FlightGlobals.ActiveVessel.SetWorldVelocity(Vector3d.zero);
            return null;
        }

        private static Part PartToBoard(string vessel) => FlightGlobals.Vessels.First(v => v.id == new Guid(vessel)).parts
            .First(p => p.airlock != null && p.protoModuleCrew.Count < p.CrewCapacity);

        public static object Board(string[] args)
        {
            var part = PartToBoard(args[0]);
            AccessTools.Method(typeof(KerbalEVA), "proceedAndBoard").Invoke(FlightGlobals.ActiveVessel.evaController, new object[] { part });
            return part.flightID;
        }

        /// <summary>
        /// ask, give &lt;player&gt;, press &lt;button of the question&gt;, sas,
        /// halt (stops the turn of the vessel at once), state. Returns the question that the pilot sees with its countdown, or null, and
        /// how many seconds the player who asked still waits, or null.
        /// </summary>
        public static object Control(string[] args)
        {
            var question = UnityEngine.Object.FindObjectsOfType<PopupDialog>().FirstOrDefault(d => d.dialogToDisplay?.name.StartsWith("LmpControlRequest") == true);
            switch (args[0])
            {
                case "ask": AboardSystem.Singleton.Requests.Ask(); break;
                case "give": AboardSystem.Singleton.Requests.Answer(args[1], true, false); break;
                case "sas": FlightGlobals.ActiveVessel.ActionGroups.ToggleGroup(KSPActionGroup.SAS); break;
                case "halt": Halt(FlightGlobals.ActiveVessel); break;
                case "press": question.dialogToDisplay.Options.OfType<DialogGUIButton>().First(b => b.OptionText == args[1]).OptionSelected(); break;
            }

            return new Dictionary<string, object>
            {
                ["question"] = question?.dialogToDisplay.Options.OfType<DialogGUILabel>().First().GetString(),
                ["waits"] = AboardSystem.Singleton.Requests.SecondsLeft,
            };
        }

        private static void Halt(Vessel vessel)
        {
            var bodies = vessel.parts.Where(p => p.rb != null).Select(p => p.rb).ToList();
            var velocity = bodies.Aggregate(Vector3.zero, (sum, b) => sum + b.velocity * b.mass) / bodies.Sum(b => b.mass);
            foreach (var body in bodies)
            {
                body.velocity = velocity;
                body.angularVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// Applies a report that the kerbal of another player sits in the given part and seat. Returns the part of every kerbal.
        /// </summary>
        public static object Seat(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            CrewSeats.Seat(vessel, vessel.GetVesselCrew().First(k => k.name == args[0]), new CrewSeat(uint.Parse(args[1]), int.Parse(args[2])));
            return vessel.parts.SelectMany(p => p.protoModuleCrew.Select(k => new { Part = p, Kerbal = k })).ToDictionary(c => c.Kerbal.name, c => c.Part.flightID);
        }

        /// <summary>
        /// Splits the vessel above the given part.
        /// </summary>
        public static object Decouple(string[] args)
        {
            FlightGlobals.ActiveVessel.parts.First(p => p.flightID == uint.Parse(args[0])).decouple(0);
            return FlightGlobals.ActiveVessel.id;
        }

        /// <summary>
        /// Sends our vessel in the way that makes every other player destroy and build it again.
        /// </summary>
        public static object Rebuild()
        {
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(FlightGlobals.ActiveVessel, true, "test");
            return null;
        }

        private static object Describe(Part part, ProtoCrewMember kerbal)
        {
            var body = kerbal.KerbalRef;
            // A body out of its seat is a child of the part it is in.
            var interior = body == null ? null : body.GetComponentInParent<InternalModel>();
            return new Dictionary<string, object>
            {
                ["player"] = LockSystem.LockQuery.GetAvatarPlayer(kerbal.name),
                ["part"] = part.flightID,
                ["partName"] = part.partInfo.name,
                ["seat"] = kerbal.seatIdx,
                ["inSeat"] = body != null && kerbal.seat != null && body.transform.IsChildOf(kerbal.seat.seatTransform),
                ["body"] = interior == null ? null : Place(interior.part, body.transform.position, body.transform.rotation),
                ["eyes"] = interior == null ? null : Place(interior.part, body.transform.TransformPoint(body.eyeInitialPos), body.transform.rotation),
            };
        }

        private static object Place(Part part, Vector3 position, Quaternion rotation)
        {
            var interior = part.internalModel.transform;
            var local = interior.InverseTransformPoint(position);
            var turn = Quaternion.Inverse(interior.rotation) * rotation;
            return new Dictionary<string, object>
            {
                ["part"] = part.flightID,
                ["position"] = new[] { local.x, local.y, local.z },
                ["rotation"] = new[] { turn.x, turn.y, turn.z, turn.w },
            };
        }
    }
}
