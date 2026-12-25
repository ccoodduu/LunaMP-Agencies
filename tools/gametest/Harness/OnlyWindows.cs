using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LmpTestHarness
{
    /// <summary>
    /// Draws every frame, but only the windows and KSP's UI. Without a graphics card a frame with the world takes seconds, and a test that clicks and types
    /// needs many frames.
    /// </summary>
    internal static class OnlyWindows
    {
        private static readonly Dictionary<Camera, int> Masks = new Dictionary<Camera, int>();
        private static int _interval;

        public static bool AreDrawn { get; private set; }

        public static void Draw(bool on)
        {
            if (on == AreDrawn) return;
            AreDrawn = on;
            if (on)
            {
                _interval = OnDemandRendering.renderFrameInterval;
                OnDemandRendering.renderFrameInterval = 1;
                Update();
                return;
            }

            OnDemandRendering.renderFrameInterval = _interval;
            foreach (var camera in Masks)
                if (camera.Key) camera.Key.cullingMask = camera.Value;
            Masks.Clear();
        }

        /// <summary>A new scene has new cameras</summary>
        public static void Update()
        {
            if (!AreDrawn) return;
            foreach (var camera in Camera.allCameras)
            {
                if (camera.name.Contains("UI") || camera.cullingMask == 0) continue;
                Masks[camera] = camera.cullingMask;
                camera.cullingMask = 0;
            }
        }
    }
}
