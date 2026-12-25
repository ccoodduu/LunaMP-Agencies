using LmpCommon.Windows;
using System.Linq;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// What KSP shows on the screen all the time, and LMP's windows should not cover when they open. Measured at KSP's scale of 100 %.
    /// </summary>
    internal static class KspScreen
    {
        private static float Scale => GameSettings.UI_SCALE;

        public static Area[] Areas
        {
            get
            {
                var apps = FromRight(42, 0, 42, 560);
                if (HighLogic.LoadedSceneIsFlight && !MapView.MapIsEnabled)
                    return new[] { apps, Altimeter, Navball, Stages, FromRight(270, Screen.height / Scale - 110, 270, 110), new Area(0, 0, 385 * Scale, 34 * Scale) };
                return new[] { apps };
            }
        }

        private static Area Altimeter => Middle(320, 0, 85, GameSettings.UI_SCALE_ALTIMETER);
        private static Area Navball
        {
            get
            {
                var scale = Scale * GameSettings.UI_SCALE_NAVBALL;
                return new Area(Screen.width / 2f - 145 * scale, Screen.height - 250 * scale, 290 * scale, 250 * scale);
            }
        }

        private static Area Stages => new Area(0, Screen.height - 320 * Scale, 185 * Scale, 320 * Scale);

        private static Area Middle(float width, float top, float height, float scale) =>
            new Area(Screen.width / 2f - width / 2 * Scale * scale, top, width * Scale * scale, height * Scale * scale);

        private static Area FromRight(float right, float top, float width, float height) =>
            new Area(Screen.width - right * Scale, top * Scale, width * Scale, height * Scale);
    }
}
