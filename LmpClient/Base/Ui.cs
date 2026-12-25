using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// LMP's windows follow the scale of the UI that the player chose in KSP. The size of the screen and the mouse are in the units of these windows.
    /// </summary>
    public static class Ui
    {
        /// <summary>The highest windows need this much</summary>
        private const float LeastHeight = 600;

        /// <summary>KSP has 0 before it has read its settings</summary>
        public static float Scale => GameSettings.UI_SCALE < 0.5f ? 1 : Mathf.Min(GameSettings.UI_SCALE, Mathf.Max(1, Screen.height / LeastHeight));

        public static float Width => Screen.width / Scale;

        public static float Height => Screen.height / Scale;

        /// <summary>From the top left corner</summary>
        public static Vector2 Mouse => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y) / Scale;

        public static Matrix4x4 Matrix => Matrix4x4.Scale(new Vector3(Scale, Scale, 1));
    }
}
