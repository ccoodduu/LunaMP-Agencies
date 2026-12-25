using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Base
{
    /// <summary>
    /// Where LMP's windows are on the screen. Each one says so every time it is drawn.
    /// </summary>
    internal static class OpenWindows
    {
        private static readonly List<Rect> Places = new List<Rect>();
        private static int _frame;

        /// <summary>
        /// While a scene loads nothing is drawn, and then the mouse is over no window.
        /// </summary>
        public static bool MouseIsOver => _frame >= Time.frameCount - 1 &&
                                          Places.Any(place => place.Contains(new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y)));

        public static void Add(Rect place)
        {
            if (_frame != Time.frameCount) Places.Clear();
            _frame = Time.frameCount;
            Places.Add(place);
        }
    }
}
