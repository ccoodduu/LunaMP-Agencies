using LmpCommon.Windows;
using System;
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
        private static List<Tuple<string, Rect>> _now = new List<Tuple<string, Rect>>(), _before = new List<Tuple<string, Rect>>();
        private static int _frame;

        public static bool MouseIsOver
        {
            get
            {
                // While a scene loads nothing is drawn.
                if (_frame < Time.frameCount - 1) return false;
                var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                return All.Any(w => w.Item2.Contains(mouse));
            }
        }

        /// <summary>Those that were not drawn yet in this frame are where they were in the last one</summary>
        private static IEnumerable<Tuple<string, Rect>> All => _frame == Time.frameCount ? _now.Concat(_before) : _now;

        public static ICollection<Area> OthersThan(string name) =>
            All.Where(w => w.Item1 != name).Select(w => new Area(w.Item2.x, w.Item2.y, w.Item2.width, w.Item2.height)).Distinct().ToArray();

        public static void Add(string name, Rect place)
        {
            if (_frame != Time.frameCount)
            {
                var old = _before;
                _before = _now;
                _now = old;
                _now.Clear();
                _frame = Time.frameCount;
            }

            _now.Add(Tuple.Create(name, place));
        }
    }
}
