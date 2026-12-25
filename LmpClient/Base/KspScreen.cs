using LmpCommon.Windows;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// What KSP shows on the screen all the time, and LMP's windows should not cover when they open
    /// </summary>
    internal static class KspScreen
    {
        public static Area[] Areas
        {
            get
            {
                var bar = new Area(0, 0, Ui.Width, 32);
                if (HighLogic.LoadedScene == GameScenes.SPACECENTER) return new[] { bar, new Area(Ui.Width - 215, Ui.Height - 42, 215, 42) };
                if (HighLogic.LoadedSceneIsEditor)
                    return new[] { bar, new Area(0, 0, 268, Ui.Height), new Area(Ui.Width - 80, 100, 80, Ui.Height), new Area(Ui.Width - 380, Ui.Height - 42, 380, 42) };

                var apps = new Area(Ui.Width - 42, 0, 42, 560);
                if (!HighLogic.LoadedSceneIsFlight || MapView.MapIsEnabled) return new[] { apps };
                return new[]
                {
                    apps,
                    InTheMiddle(320, 85, GameSettings.UI_SCALE_ALTIMETER, true),
                    InTheMiddle(290, 250, GameSettings.UI_SCALE_NAVBALL, false),
                    new Area(0, Ui.Height - 320, 185, 320), // stages
                    new Area(Ui.Width - 270, Ui.Height - 110, 270, 110), // crew
                    new Area(0, 0, 385, 34) // time
                };
            }
        }

        private static Area InTheMiddle(float width, float height, float scale, bool isOnTop) =>
            new Area((Ui.Width - width * scale) / 2, isOnTop ? 0 : Ui.Height - height * scale, width * scale, height * scale);
    }
}
