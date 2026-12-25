using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Windows
{
    /// <summary>
    /// Where a window opens
    /// </summary>
    public static class WindowPlaces
    {
        private const int Step = 20;

        /// <summary>
        /// Moves the window completely into the screen. One that is larger than the screen shows its top left corner.
        /// </summary>
        public static Area Inside(Area window, float screenWidth, float screenHeight) =>
            window.At(Math.Max(0, Math.Min(window.X, screenWidth - window.Width)), Math.Max(0, Math.Min(window.Y, screenHeight - window.Height)));

        /// <summary>
        /// The place as a share of the free room, from 0 to 1. So a window at the right edge is at the right edge of a larger screen, too.
        /// </summary>
        public static float Share(float position, float size, float screen) => size >= screen ? 0 : Math.Max(0, Math.Min(1, position / (screen - size)));

        public static float Position(float share, float size, float screen) => (float)Math.Round(Math.Max(0, screen - size) * share);

        /// <summary>
        /// The place that covers the least of the other windows and of what KSP shows there, as near as possible to where the window wants to be.
        /// </summary>
        public static Area Find(Area wanted, float screenWidth, float screenHeight, ICollection<Area> windows, ICollection<Area> ksp)
        {
            wanted = Inside(wanted, screenWidth, screenHeight);

            // A pixel of another window is worse than one of KSP, because both would be hard to read. Any of the two is worse than a long way.
            float Covers(Area place) => windows.Sum(place.Overlap) * 3 + ksp.Sum(place.Overlap);
            if (Covers(wanted) == 0) return wanted;
            float Way(Area place) => Math.Abs(place.X - wanted.X) + Math.Abs(place.Y - wanted.Y);

            var places = from x in Steps(screenWidth - wanted.Width)
                         from y in Steps(screenHeight - wanted.Height)
                         select wanted.At(x, y);
            return places.Concat(new[] { wanted }).OrderBy(Covers).ThenBy(Way).First();
        }

        private static IEnumerable<float> Steps(float room)
        {
            for (float at = 0; at < room; at += Step) yield return at;
            yield return Math.Max(0, room);
        }
    }
}
