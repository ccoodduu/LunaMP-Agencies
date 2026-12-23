using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.Aboard;
using UnityEngine;

namespace LmpTestHarness
{
    /// <summary>
    /// Drives FreeIva through reflection, so the harness also loads without it: unbuckle, walk &lt;seconds&gt;, turn &lt;degrees&gt;, look &lt;kerbal&gt;,
    /// hatches, gohatch &lt;hatch&gt; (stands in front of it and looks at it), open &lt;hatch&gt;, sit &lt;part&gt; &lt;seat&gt;, go &lt;part&gt; &lt;seat&gt; (stands where that seat is, as if it had walked there), state,
    /// props (the things to take, by part and number), prop &lt;part&gt; &lt;number&gt; (where it is), grab &lt;part&gt; &lt;number&gt;, throw.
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
                case "hatches":
                    return Hatches().Select(h => new Dictionary<string, object>
                    {
                        ["part"] = h.part.flightID,
                        ["name"] = h.name,
                        ["connected"] = (UnityEngine.Object)AccessTools.Property(h.GetType(), "ConnectedHatch").GetValue(h, null) != null,
                        ["open"] = AccessTools.Property(h.GetType(), "DesiredOpen").GetValue(h, null),
                        ["outside"] = AccessTools.Property(h.GetType(), "CanEVA").GetValue(h, null),
                    }).ToList();
                case "open":
                    var hatch = Hatches()[int.Parse(args[1])];
                    AccessTools.Method(hatch.GetType(), "SetDesiredOpen").Invoke(hatch, new object[] { true });
                    break;
                case "gohatch":
                    GoToHatch((Component)AccessTools.Field(addon, "KerbalIva").GetValue(instance), Hatches()[int.Parse(args[1])]);
                    break;
                case "props":
                    return FlightGlobals.ActiveVessel.parts.Where(p => p.internalModel != null)
                        .SelectMany(p => PropsOf(p).Select((m, i) => new object[] { p.flightID, i, m.internalProp.name })).ToList();
                case "prop":
                    return PlaceOfProp(PartOf(args), int.Parse(args[2]));
                case "grab":
                    var prop = PropsOf(PartOf(args))[int.Parse(args[2])];
                    AccessTools.Method(prop.GetType(), "OnPropMouseUp").Invoke(prop, null);
                    break;
                case "throw":
                    AccessTools.Method(AccessTools.TypeByName("FreeIva.PhysicalProp"), "ThrowProp").Invoke(null, null);
                    break;
                case "turn":
                    var controller = AccessTools.Field(addon, "KerbalIva").GetValue(instance);
                    AccessTools.Method(controller.GetType(), "SetCameraOrientation").Invoke(controller,
                        new object[] { InternalCamera.Instance.transform.rotation * Quaternion.Euler(0, float.Parse(args[1]), 0) });
                    break;
                case "look":
                    var target = FlightGlobals.ActiveVessel.GetVesselCrew().Find(k => k.name == args[1]).KerbalRef.transform;
                    var eyes = InternalCamera.Instance.transform;
                    var anchor = AccessTools.Field(addon, "KerbalIva").GetValue(instance);
                    AccessTools.Method(anchor.GetType(), "SetCameraOrientation").Invoke(anchor,
                        new object[] { Quaternion.LookRotation(target.TransformPoint(0, 0.4f, 0) - eyes.position, target.up) });
                    break;
                case "sit":
                    AccessTools.Field(addon, "TargetedSeat").SetValue(instance, Seat(args));
                    AccessTools.Method(addon, "Buckle").Invoke(instance, null);
                    break;
                case "go":
                    var seat = Seat(args);
                    AboardSystem.Walker.StandUpAt(seat.internalModel.part, seat.internalModel.transform.InverseTransformPoint(seat.seatTransform.position), Quaternion.identity);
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
                ["speed"] = body.GetComponent<Rigidbody>().velocity.magnitude,
            };
        }

        private static List<InternalModule> Hatches() => FlightGlobals.ActiveVessel.parts.Where(p => p.internalModel != null)
            .SelectMany(p => p.internalModel.GetComponentsInChildren(AccessTools.TypeByName("FreeIva.FreeIvaHatch"))).Cast<InternalModule>().ToList();

        private static void GoToHatch(Component body, InternalModule hatch)
        {
            var inwards = (Vector3)AccessTools.Field(hatch.GetType(), "inwardsDirection").GetValue(hatch);
            body.transform.position = hatch.transform.TransformPoint(inwards * 0.4f);
            AccessTools.Method(body.GetType(), "SetCameraOrientation").Invoke(body,
                new object[] { Quaternion.LookRotation(-hatch.transform.TransformDirection(inwards), hatch.internalModel.transform.up) });
        }

        private static InternalSeat Seat(string[] args) => PartOf(args).internalModel.seats[int.Parse(args[2])];

        private static Part PartOf(string[] args) => FlightGlobals.ActiveVessel.parts.Find(p => p.flightID == uint.Parse(args[1]));

        private static readonly Dictionary<InternalModel, List<InternalModule>> Props = new Dictionary<InternalModel, List<InternalModule>>();

        /// <summary>
        /// Remembered, because a thing in the hands leaves its interior.
        /// </summary>
        private static List<InternalModule> PropsOf(Part part) => Props.TryGetValue(part.internalModel, out var known) ? known
            : Props[part.internalModel] = part.internalModel.GetComponentsInChildren(AccessTools.TypeByName("FreeIva.PhysicalProp"), true).Cast<InternalModule>().ToList();

        private static object PlaceOfProp(Part part, int number)
        {
            var prop = PropsOf(part)[number];
            var collider = (Collider)AccessTools.Field(prop.GetType(), "m_collider").GetValue(prop);
            var interior = part.internalModel.transform;
            var position = interior.InverseTransformPoint(collider.transform.position);
            var rotation = Quaternion.Inverse(interior.rotation) * collider.transform.rotation;
            return new Dictionary<string, object>
            {
                ["part"] = part.flightID,
                // Left on the camera when the interior it belongs to is gone
                ["ghosts"] = InternalCamera.Instance.GetComponentsInChildren(AccessTools.TypeByName("FreeIva.PhysicalProp+CollisionTracker"), true).Length,
                ["held"] = ReferenceEquals(AccessTools.Property(prop.GetType(), "HeldProp").GetValue(null, null), prop),
                ["position"] = new[] { position.x, position.y, position.z },
                ["rotation"] = new[] { rotation.x, rotation.y, rotation.z, rotation.w },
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
