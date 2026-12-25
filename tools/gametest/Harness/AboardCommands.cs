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
        /// KSP fills the seats of the first part only.
        /// </summary>
        public static void FillSeats(VesselCrewManifest manifest, int crew)
        {
            foreach (var part in manifest.PartManifests)
                for (var seat = part.GetPartCrew().Length - 1; seat >= 0 && manifest.CrewCount > crew; seat--)
                    if (part.GetPartCrew()[seat] != null) part.RemoveCrewFromSeat(seat);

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
                ["engineer"] = AboardSystem.Singleton.Roles.PlayerWith(AboardRole.Engineer),
                ["navigator"] = AboardSystem.Singleton.Roles.PlayerWith(AboardRole.Navigator),
                ["feet"] = walking ? Place(part, part.internalModel.transform.TransformPoint(feet), part.internalModel.transform.rotation * rotation) : null,
                ["eyes"] = walking ? Place(part, InternalCamera.Instance.transform.position, InternalCamera.Instance.transform.rotation) : null,
                ["posture"] = posture.ToString(),
                ["target"] = FlightGlobals.fetch.VesselTarget?.GetName(),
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
        /// Puts the kerbal on EVA in front of the hatch of another vessel. Boarding from far away breaks the camera of KSP. Returns the part.
        /// </summary>
        public static object ToHatch(string[] args)
        {
            var part = PartToBoard(args);
            var hatch = part.airlock;
            FlightGlobals.ActiveVessel.SetPosition(hatch.position + hatch.forward * 1.5f);
            FlightGlobals.ActiveVessel.SetWorldVelocity(Vector3d.zero);
            return part.flightID;
        }

        /// <param name="args">The vessel, and the part when it matters. That one can have left with another vessel</param>
        private static Part PartToBoard(string[] args) => args.Length > 1
            ? FlightGlobals.Vessels.SelectMany(v => v.parts).First(p => p.flightID == uint.Parse(args[1]))
            : FlightGlobals.Vessels.First(v => v.id == new Guid(args[0])).parts.First(p => p.airlock != null && p.protoModuleCrew.Count < p.CrewCapacity);

        public static object Board(string[] args)
        {
            var part = PartToBoard(args);
            FlightGlobals.ActiveVessel.evaController.BoardPart(part);
            return part.flightID;
        }

        /// <summary>
        /// Gives the kerbal on EVA the result of an experiment to carry.
        /// </summary>
        public static object Experiment()
        {
            FlightGlobals.ActiveVessel.FindPartModuleImplementing<ModuleScienceContainer>().AddData(new ScienceData(1, 1, 0, "crewReport@KerbinInSpaceLow", "Report"));
            return null;
        }

        /// <summary>
        /// Puts a repair kit into an inventory of a vessel, as a kerbal on EVA can.
        /// </summary>
        public static object Stow(string[] args)
        {
            var inventory = VesselCommands.Find(args[0]).FindPartModulesImplementing<ModuleInventoryPart>().First(i => i.storedParts.Count < i.InventorySlots);
            return inventory.StoreCargoPartAtSlot("evaRepairKit", Enumerable.Range(0, inventory.InventorySlots).First(slot => !inventory.storedParts.ContainsKey(slot)));
        }

        /// <summary>
        /// The experiments and stored parts of a vessel, by part.
        /// </summary>
        public static object Cargo(string[] args)
        {
            var vessel = VesselCommands.Find(args[0]);
            return vessel.FindPartModulesImplementing<ModuleScienceContainer>().SelectMany(c => c.GetData().Select(d => $"{c.part.flightID} {d.subjectID}"))
                .Concat(vessel.FindPartModulesImplementing<ModuleInventoryPart>().SelectMany(i => i.storedParts.Values.Select(p => $"{i.part.flightID} {p.partName}")))
                .OrderBy(c => c).ToList();
        }

        /// <summary>
        /// Plans a maneuver and sets a planet or moon as the target, when one is given. Returns what only the pilot has.
        /// </summary>
        public static object Plan(string[] args)
        {
            var vessel = FlightGlobals.ActiveVessel;
            if (args.Length > 0)
            {
                vessel.patchedConicSolver.AddManeuverNode(Planetarium.GetUniversalTime() + 1000).DeltaV = new Vector3d(0, 0, 12);
                vessel.patchedConicSolver.UpdateFlightPlan();
                FlightGlobals.fetch.SetVesselTarget(FlightGlobals.Bodies.First(b => b.bodyName == args[0]));
            }

            return new Dictionary<string, object>
            {
                ["maneuvers"] = vessel.patchedConicSolver.maneuverNodes.Select(n => Math.Round(n.DeltaV.z, 1)).ToList(),
                ["target"] = (FlightGlobals.fetch.VesselTarget as CelestialBody)?.bodyName,
                ["experiments"] = vessel.FindPartModulesImplementing<ModuleScienceContainer>().Sum(c => c.GetData().Length),
            };
        }

        /// <summary>
        /// A kerbal with the same name as one of ours, from a vessel of another mission, goes outside. Returns our crew.
        /// </summary>
        public static object Namesake(string[] args)
        {
            var eva = VesselCommands.Find(args[0]).BackupVessel();
            eva.vesselID = Guid.NewGuid();
            eva.protoPartSnapshots[0].missionID += uint.Parse(args[2]);
            eva.protoPartSnapshots[0].protoCrewNames[0] = args[1];
            CrewSeats.KeepOutside(eva);
            return FlightGlobals.ActiveVessel.GetVesselCrew().Select(k => k.name).ToList();
        }

        /// <summary>
        /// ask [role], give &lt;player&gt; [role], takeback &lt;role&gt;, press &lt;button of the question&gt; [player who asked], sas,
        /// halt (stops the turn of the vessel at once), state, questions (all that the pilot sees). Returns the question that the pilot sees with its countdown, or null, and
        /// how many seconds the player who asked still waits, or null.
        /// </summary>
        public static object Control(string[] args)
        {
            var questions = UnityEngine.Object.FindObjectsOfType<PopupDialog>().Where(d => d.dialogToDisplay?.name.StartsWith("LmpControlRequest") == true)
                .OrderBy(d => d.dialogToDisplay.message).ToList();
            var question = args[0] == "press" && args.Length > 2 ? questions.First(q => q.dialogToDisplay.message.StartsWith(args[2])) : questions.FirstOrDefault();
            switch (args[0])
            {
                case "ask": AboardSystem.Singleton.Requests.Ask(Role(args, 1)); break;
                case "give": AboardSystem.Singleton.Requests.Answer(args[1], Role(args, 2), true, false); break;
                case "takeback": AboardSystem.Singleton.Roles.TakeBack(Role(args, 1)); break;
                case "sas": FlightGlobals.ActiveVessel.ActionGroups.ToggleGroup(KSPActionGroup.SAS); break;
                case "halt": Halt(FlightGlobals.ActiveVessel); break;
                case "press":
                    question.dialogToDisplay.Options.OfType<DialogGUIButton>().First(b => b.OptionText.StartsWith(args[1])).OptionSelected();
                    question.Dismiss();
                    break;
                case "questions": return questions.Select(q => q.dialogToDisplay.message).ToList();
                case "buttons": return questions.Select(q => q.dialogToDisplay.Options.OfType<DialogGUIButton>().Select(b => b.GetString()).ToList()).ToList();
            }

            return new Dictionary<string, object>
            {
                ["question"] = question?.dialogToDisplay.Options.OfType<DialogGUILabel>().First().GetString(),
                ["waits"] = AboardSystem.Singleton.Requests.SecondsLeft,
            };
        }

        private static AboardRole Role(string[] args, int index) => args.Length > index ? (AboardRole)Enum.Parse(typeof(AboardRole), args[index]) : AboardRole.Pilot;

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
            var part = FlightGlobals.ActiveVessel.parts.First(p => p.flightID.ToString() == args[0] || p.partInfo.name.StartsWith(args[0]));
            part.decouple(0);
            return part.vessel.id;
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
                ["owner"] = LockSystem.LockQuery.GetKerbalLockOwner(kerbal.name),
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
