using System;
using System.Linq;

namespace LmpCommon.Keys
{
    /// <summary>
    /// What the player does, as far as it decides which keys of KSP do something
    /// </summary>
    public struct KeyMoment
    {
        public bool InEditor, InFlight, OnFoot;

        /// <summary>The thrusters of the vessel that the player flies are on</summary>
        public bool WithRcs;
    }

    /// <summary>
    /// Whether one of KSP's keys does something right now. KSP itself only says what a key is bound to.
    /// </summary>
    public static class KeyUse
    {
        private static readonly string[] InEveryScene =
            { "CAMERA_", "ZOOM_", "SCROLL_", "TIME_WARP_", "QUICK", "PAUSE", "MODIFIER_KEY", "TAKE_SCREENSHOT", "TOGGLE_UI", "TOGGLE_STATUS_SCREEN" };

        /// <param name="binding">The name of the field in KSP's GameSettings</param>
        public static bool Works(string binding, KeyMoment moment)
        {
            bool Is(string beginning) => binding.StartsWith(beginning, StringComparison.Ordinal);

            if (Is("Editor_")) return moment.InEditor;
            if (Is("EVA_")) return moment.InFlight && moment.OnFoot;
            if (Is("TRANSLATE_")) return moment.InFlight && moment.WithRcs;
            return moment.InFlight || InEveryScene.Any(Is);
        }
    }
}
