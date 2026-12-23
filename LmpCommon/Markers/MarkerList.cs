using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Markers
{
    /// <summary>
    /// The rules for the markers of a universe: who may see and change them, and what they may contain.
    /// </summary>
    public class MarkerList
    {
        public const int MaxLength = 100;
        public const int MaxCount = 200;
        private const int MaxBodyLength = 50;

        public List<SharedMarker> Markers = new List<SharedMarker>();

        public static bool Sees(SharedMarker marker, Guid agency) => marker.AgencyId == Guid.Empty || marker.AgencyId == agency;

        public SharedMarker[] SeenBy(Guid agency) => Markers.Where(m => Sees(m, agency)).Select(m => m.Copy()).ToArray();

        /// <summary>
        /// Adds the marker, or changes the text of the one with the same id and who sees it. False when that is not allowed.
        /// </summary>
        public bool Set(SharedMarker wanted, string player, Guid agency)
        {
            var text = Clean(wanted.Text);
            if (text.Length == 0) return false;

            var agencyId = wanted.AgencyId == Guid.Empty ? Guid.Empty : agency;
            var existing = Markers.FirstOrDefault(m => m.Id == wanted.Id);
            if (existing != null)
            {
                if (!Sees(existing, agency)) return false;
                existing.Text = text;
                existing.AgencyId = agencyId;
                return true;
            }

            // A change comes without a place, so it is dropped when somebody has removed the marker.
            if (wanted.Id == Guid.Empty || Markers.Count >= MaxCount || !IsPlace(wanted)) return false;
            var marker = wanted.Copy();
            marker.Text = text;
            marker.Player = player;
            marker.AgencyId = agencyId;
            Markers.Add(marker);
            return true;
        }

        public bool Remove(Guid id, Guid agency) => Markers.RemoveAll(m => m.Id == id && Sees(m, agency)) > 0;

        private static bool IsPlace(SharedMarker marker) => marker.Body.Length > 0 && marker.Body.Length <= MaxBodyLength &&
            Math.Abs(marker.Latitude) <= 90 && Math.Abs(marker.Longitude) <= 360 && Math.Abs(marker.Altitude) < 1e15;

        private static string Clean(string text)
        {
            var line = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return line.Length > MaxLength ? line.Substring(0, MaxLength).Trim() : line;
        }
    }
}
