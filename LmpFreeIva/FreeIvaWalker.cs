using HarmonyLib;
using LmpClient.Systems.Aboard;
using LmpCommon.Aboard;
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpFreeIva
{
    /// <summary>
    /// Reads and sets where the player is in FreeIva. FreeIva's controller is a capsule with the eyes near its top.
    /// </summary>
    internal class FreeIvaWalker : IWalker
    {
        internal static readonly Type Addon = Find("FreeIva.KerbalIvaAddon");
        private static readonly Type Controller = Find("FreeIva.KerbalIvaController");
        private static readonly Type Main = Find("FreeIva.FreeIva");
        private static readonly FieldInfo[] Keys = AccessTools.GetDeclaredFields(Find("FreeIva.Settings")).Where(f => f.IsStatic && f.FieldType == typeof(KeyCode)).ToArray();

        private readonly Func<object> _instance = AccessTools.MethodDelegate<Func<object>>(Need(AccessTools.PropertyGetter(Addon, "Instance"), "Instance"));
        private readonly Func<Part> _currentPart = AccessTools.MethodDelegate<Func<Part>>(Need(AccessTools.PropertyGetter(Main, "CurrentPart"), "CurrentPart"));
        private readonly Action<InternalModel> _setCurrentPart = AccessTools.MethodDelegate<Action<InternalModel>>(Need(AccessTools.Method(Main, "SetCurrentPart"), "SetCurrentPart"));
        private readonly FieldInfo _buckled = Need(AccessTools.Field(Addon, "buckled"), "buckled");
        private readonly FieldInfo _controller = Need(AccessTools.Field(Addon, "KerbalIva"), "KerbalIva");
        private readonly MethodInfo _unbuckle = Need(AccessTools.Method(Addon, "Unbuckle"), "Unbuckle");
        private readonly FieldInfo _capsule = Need(AccessTools.Field(Controller, "KerbalCollider"), "KerbalCollider");
        private readonly FieldInfo _cameraAnchor = Need(AccessTools.Field(Controller, "CameraAnchor"), "CameraAnchor");
        private readonly FieldInfo _orientation = Need(AccessTools.Field(Controller, "currentRelativeOrientation"), "currentRelativeOrientation");
        private readonly MethodInfo _isUpright = Need(AccessTools.Method(Controller, "UseRelativeMovement"), "UseRelativeMovement");
        private readonly MethodInfo _look = Need(AccessTools.Method(Controller, "SetCameraOrientation"), "SetCameraOrientation");

        public bool Uses(KeyCode key) => Keys.Any(k => (KeyCode)k.GetValue(null) == key);

        public bool TryGetFeet(out Part part, out AboardPosture posture, out Vector3 position, out Quaternion rotation)
        {
            part = null;
            posture = AboardPosture.Seated;
            position = Vector3.zero;
            rotation = Quaternion.identity;

            var addon = _instance();
            if (addon == null || (bool)_buckled.GetValue(addon)) return false;
            part = _currentPart();
            if (part == null || part.internalModel == null) return false;

            var interior = part.internalModel.transform;
            Feet(_controller.GetValue(addon), out posture, out position, out rotation);
            position = interior.InverseTransformPoint(position);
            rotation = Quaternion.Inverse(interior.rotation) * rotation;
            return true;
        }

        public void StandUpAt(Part part, Vector3 position, Quaternion rotation)
        {
            var addon = _instance();
            _unbuckle.Invoke(addon, new object[] { false });
            if ((bool)_buckled.GetValue(addon)) return;

            var interior = part.internalModel.transform;
            var controller = _controller.GetValue(addon);
            _look.Invoke(controller, new object[] { interior.rotation * rotation });
            Feet(controller, out _, out var feet, out _);
            ((Component)controller).transform.position += interior.TransformPoint(position) - feet;
            // KSP measures an acceleration that is not there after it built a vessel. The body keeps the speed from that, and would float away.
            ((Component)controller).GetComponent<Rigidbody>().velocity = Vector3.zero;
            _setCurrentPart(part.internalModel);
        }

        public bool IsComingIn { get; internal set; }

        /// <summary>
        /// Gives the body a speed towards where the player looks. FreeIva slows it down again
        /// </summary>
        internal void FloatOn(float speed)
        {
            var addon = _instance();
            if ((bool)_buckled.GetValue(addon)) return;
            ((Component)_controller.GetValue(addon)).GetComponent<Rigidbody>().velocity = InternalCamera.Instance.transform.forward * speed;
        }

        public void MoveHatch(Part part, int index, bool open) => Hatches.Move(part, index, open);

        public bool TryGetHeldProp(out Part part, out int index) => Props.TryGetHeld(out part, out index);

        public void LetGoOfProp() => Props.LetGo();

        public bool TryGetProp(Part home, int index, out Part part, out Vector3 position, out Quaternion rotation) =>
            Props.TryGet(home, index, out part, out position, out rotation);

        public void HoldProp(Part home, int index, Kerbal kerbal) => Props.Hold(home, index, kerbal);

        public bool PutProp(Part home, int index, Part part, Vector3 position, Quaternion rotation, bool atOnce) =>
            Props.Put(home, index, part, position, rotation, atOnce);

        public void RemoveProp(Part home, int index) => Props.Remove(home, index);

        private void Feet(object controller, out AboardPosture posture, out Vector3 position, out Quaternion rotation)
        {
            var transform = ((Component)controller).transform;
            if ((bool)_isUpright.Invoke(controller, null))
            {
                var capsule = (CapsuleCollider)_capsule.GetValue(controller);
                posture = AboardPosture.Walking;
                position = transform.position + transform.up * (capsule.center.y - capsule.height / 2);
                rotation = transform.rotation * Quaternion.Euler(0, ((Vector3)_orientation.GetValue(controller)).y, 0);
            }
            else
            {
                var eyes = (Transform)_cameraAnchor.GetValue(controller);
                posture = AboardPosture.Floating;
                position = eyes.position - eyes.rotation * CameraManager.Instance.IVACameraActiveKerbal.eyeInitialPos;
                rotation = eyes.rotation;
            }
        }

        internal static Type Find(string name) => AccessTools.TypeByName(name) ?? throw new MissingMemberException(name);

        internal static T Need<T>(T member, string name) where T : MemberInfo => member ?? throw new MissingMemberException(name);
    }
}
