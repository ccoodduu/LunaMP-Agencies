namespace LmpClient.Base
{
    /// <summary>
    /// What a window keeps from KSP
    /// </summary>
    public static class WindowLock
    {
        /// <summary>
        /// A click must not go through the window, but the camera may move.
        /// </summary>
        public const ControlTypes Hovering = ControlTypes.ALLBUTCAMERAS;

        /// <summary>
        /// No letter may do anything. C and V change the camera.
        /// </summary>
        public const ControlTypes Typing = ControlTypes.ALLBUTCAMERAS | ControlTypes.CAMERAMODES | ControlTypes.CAMERACONTROLS;

        public static void Set(string name, ControlTypes wanted)
        {
            if (InputLockManager.GetControlLock(name) == wanted) return;
            if (wanted == ControlTypes.None) InputLockManager.RemoveControlLock(name);
            else InputLockManager.SetControlLock(wanted, name);
        }
    }
}
