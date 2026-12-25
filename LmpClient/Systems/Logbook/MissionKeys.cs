using LmpClient.Base;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace LmpClient.Systems.Logbook
{
    /// <summary>
    /// Puts the keys that the player has set into the texts of the missions, for words such as {stage}.
    /// </summary>
    public static class MissionKeys
    {
        // KSP reads the settings after this class can be there, so each one is looked up when it is shown.
        private static readonly Dictionary<string, Func<KeyBinding>> Keys = new Dictionary<string, Func<KeyBinding>>
        {
            ["nosedown"] = () => GameSettings.PITCH_DOWN, ["noseup"] = () => GameSettings.PITCH_UP, ["noseleft"] = () => GameSettings.YAW_LEFT, ["noseright"] = () => GameSettings.YAW_RIGHT,
            ["rollleft"] = () => GameSettings.ROLL_LEFT, ["rollright"] = () => GameSettings.ROLL_RIGHT, ["sas"] = () => GameSettings.SAS_TOGGLE, ["stage"] = () => GameSettings.LAUNCH_STAGES,
            ["full"] = () => GameSettings.THROTTLE_FULL, ["cutoff"] = () => GameSettings.THROTTLE_CUTOFF, ["map"] = () => GameSettings.MAP_VIEW_TOGGLE,
            ["faster"] = () => GameSettings.TIME_WARP_INCREASE, ["slower"] = () => GameSettings.TIME_WARP_DECREASE,
            ["rcs"] = () => GameSettings.RCS_TOGGLE, ["forward"] = () => GameSettings.TRANSLATE_FWD, ["back"] = () => GameSettings.TRANSLATE_BACK, ["left"] = () => GameSettings.TRANSLATE_LEFT,
            ["right"] = () => GameSettings.TRANSLATE_RIGHT, ["up"] = () => GameSettings.TRANSLATE_UP, ["down"] = () => GameSettings.TRANSLATE_DOWN,
            ["one"] = () => GameSettings.CustomActionGroup1, ["two"] = () => GameSettings.CustomActionGroup2, ["legs"] = () => GameSettings.LANDING_GEAR,
            ["walkforward"] = () => GameSettings.EVA_forward, ["walkback"] = () => GameSettings.EVA_back, ["walkleft"] = () => GameSettings.EVA_left, ["walkright"] = () => GameSettings.EVA_right,
            ["jetpack"] = () => GameSettings.EVA_TogglePack, ["board"] = () => GameSettings.EVA_Board,
            ["drive"] = () => GameSettings.WHEEL_THROTTLE_UP, ["steerleft"] = () => GameSettings.WHEEL_STEER_LEFT, ["steerright"] = () => GameSettings.WHEEL_STEER_RIGHT, ["brakes"] = () => GameSettings.BRAKES,
        };

        public static string Fill(string text) => Regex.Replace(text, @"\{(\w+)\}", key => KeyNames.Of(Keys[key.Groups[1].Value]()));
    }
}
