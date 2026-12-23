using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpFreeIva
{
    /// <summary>
    /// The things that FreeIva lets a player take into the hands. They have a number: their order in the interiors of the part when those are new.
    /// FreeIva hangs a thing that this player holds in front of the camera. For the others it is at the same place in front of the eyes.
    /// </summary>
    internal static class Props
    {
        private const float CatchUpSpeed = 15;

        private static readonly Type Prop = FreeIvaWalker.Find("FreeIva.PhysicalProp");
        private static readonly MethodInfo HeldProp = FreeIvaWalker.Need(AccessTools.PropertyGetter(Prop, "HeldProp"), "HeldProp");
        private static readonly MethodInfo Throw = FreeIvaWalker.Need(AccessTools.Method(Prop, "ThrowProp"), "ThrowProp");
        private static readonly FieldInfo ColliderField = FreeIvaWalker.Need(AccessTools.Field(Prop, "m_collider"), "m_collider");
        private static readonly FieldInfo Body = FreeIvaWalker.Need(AccessTools.Field(Prop, "m_rigidBody"), "m_rigidBody");
        private static readonly FieldInfo HeldPosition = FreeIvaWalker.Need(AccessTools.Field(Prop, "heldPosition"), "heldPosition");
        private static readonly FieldInfo HeldRotation = FreeIvaWalker.Need(AccessTools.Field(Prop, "heldRotation"), "heldRotation");
        private static readonly FieldInfo HeldScale = FreeIvaWalker.Need(AccessTools.Field(Prop, "heldScale"), "heldScale");

        private class Thing
        {
            public Thing(InternalModule module)
            {
                Module = module;
                if (Collider != null) Scale = Collider.transform.lossyScale;
            }

            public InternalModule Module { get; }
            public Vector3 Scale { get; }

            /// <summary>
            /// Null when it was used up or broke
            /// </summary>
            public Collider Collider => Module == null ? null : (Collider)ColliderField.GetValue(Module);
        }

        private static readonly Dictionary<InternalModel, List<Thing>> Known = new Dictionary<InternalModel, List<Thing>>();

        public static bool TryGetHeld(out Part part, out int index)
        {
            // A thing in the hands is not in its interior any more, so give them their numbers before.
            foreach (var each in FlightGlobals.ActiveVessel.parts.Where(p => p.internalModel != null)) Of(each);

            var held = (InternalModule)HeldProp.Invoke(null, null);
            part = held == null ? null : held.part;
            index = part == null ? -1 : Of(part).FindIndex(t => t.Module == held);
            return index >= 0;
        }

        public static void LetGo() => Throw.Invoke(null, null);

        public static bool TryGet(Part home, int index, out Part part, out Vector3 position, out Quaternion rotation)
        {
            part = null;
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var collider = Find(home, index)?.Collider;
            if (collider == null) return false;

            var interior = collider.GetComponentInParent<InternalModel>();
            if (interior == null) return true;
            part = interior.part;
            position = part.internalModel.transform.InverseTransformPoint(collider.transform.position);
            rotation = Quaternion.Inverse(part.internalModel.transform.rotation) * collider.transform.rotation;
            return true;
        }

        public static void Hold(Part home, int index, Kerbal kerbal)
        {
            var thing = Find(home, index);
            var interior = kerbal == null ? null : kerbal.GetComponentInParent<InternalModel>();
            if (thing?.Collider == null || interior == null) return;

            // Not a child of the kerbal: KSP destroys that body when the kerbal goes outside.
            var place = thing.Collider.transform;
            Take(thing, interior, (Vector3)HeldScale.GetValue(thing.Module), false);
            place.position = kerbal.transform.TransformPoint(kerbal.eyeInitialPos + (Vector3)HeldPosition.GetValue(thing.Module));
            place.rotation = kerbal.transform.rotation * Quaternion.Euler((Vector3)HeldRotation.GetValue(thing.Module));
        }

        public static bool Put(Part home, int index, Part part, Vector3 position, Quaternion rotation, bool atOnce)
        {
            var thing = Find(home, index);
            if (thing?.Collider == null) return true;

            var place = thing.Collider.transform;
            Take(thing, part.internalModel, thing.Scale, true);
            var progress = atOnce ? 1 : Mathf.Clamp01(Time.deltaTime * CatchUpSpeed);
            place.localPosition = Vector3.Lerp(place.localPosition, position, progress);
            place.localRotation = Quaternion.Slerp(place.localRotation, rotation, progress);
            if (Vector3.Distance(place.localPosition, position) > 0.001f || Quaternion.Angle(place.localRotation, rotation) > 0.5f) return false;

            place.localPosition = position;
            place.localRotation = rotation;
            return true;
        }

        public static void Remove(Part home, int index)
        {
            var collider = Find(home, index)?.Collider;
            if (collider != null) collider.gameObject.SetActive(false);
        }

        /// <summary>
        /// This game does not move it any more, and nobody can grab it out of the hands of the other player.
        /// </summary>
        private static void Take(Thing thing, InternalModel interior, Vector3 scale, bool canBeGrabbed)
        {
            var place = thing.Collider.transform;
            if (place.parent != interior.transform) place.SetParent(interior.transform, true);
            place.localScale = scale;
            thing.Collider.enabled = canBeGrabbed;
            thing.Collider.isTrigger = true;
            var body = (Rigidbody)Body.GetValue(thing.Module);
            if (body != null) body.isKinematic = true;
        }

        private static Thing Find(Part part, int index) => Of(part).ElementAtOrDefault(index);

        private static List<Thing> Of(Part part)
        {
            if (Known.TryGetValue(part.internalModel, out var known)) return known;

            foreach (var gone in Known.Keys.Where(m => m == null).ToList()) Known.Remove(gone);
            return Known[part.internalModel] = Hatches.ModulesOf(part).SelectMany(m => m.internalModel.GetComponentsInChildren(Prop, true)).Distinct()
                .Cast<InternalModule>().Select(m => new Thing(m)).ToList();
        }
    }
}
