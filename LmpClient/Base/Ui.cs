using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// LMP's windows follow the scale of the UI that the player chose in KSP. The size of the screen and the mouse are in the units of these windows.
    /// </summary>
    public static class Ui
    {
        /// <summary>0 before KSP has read its settings</summary>
        public static float Scale => GameSettings.UI_SCALE < 0.5f ? 1 : GameSettings.UI_SCALE;

        public static float Width => Screen.width / Scale;

        public static float Height => Screen.height / Scale;

        /// <summary>From the top left corner</summary>
        public static Vector2 Mouse => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / Scale;

        public static Matrix4x4 Matrix => Matrix4x4.Scale(new Vector3(Scale, Scale, 1));
    }
}
