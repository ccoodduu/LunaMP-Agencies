using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LmpCommon.Markers
{
    /// <summary>
    /// The rules for the markers of a universe: who may see and change them, and what they may contain.
    /// </summary>
    public class MarkerList
    {
        public const int MaxLength = 60;

        /// <summary>
        /// So that nobody can use up the places of the others
        /// </summary>
        public const int MaxPerPlayer = 30;

        public const int MaxCount = 500;
        private const int MaxBodyLength = 50;

        public List<SharedMarker> Markers = new List<SharedMarker>();

        public static bool Sees(SharedMarker marker, Guid agency) => marker.AgencyId == Guid.Empty || marker.AgencyId == agency;

        public SharedMarker[] SeenBy(Guid agency) => Markers.Where(m => Sees(m, agency)).Select(m => m.Copy()).ToArray();

        /// <summary>
        /// Adds the marker, or changes the text of the one with the same id. Its own agency can also change who sees it.
        /// </summary>
        public MarkerRefusal Set(SharedMarker wanted, string player, Guid agency, out bool changed)
        {
            changed = false;
            var text = Clean(wanted.Text);
            if (text.Length == 0) return MarkerRefusal.NoText;

            var agencyId = wanted.AgencyId == Guid.Empty ? Guid.Empty : agency;
            var existing = Markers.FirstOrDefault(m => m.Id == wanted.Id);
            if (existing != null)
            {
                if (!Sees(existing, agency)) return MarkerRefusal.Gone;
                if (existing.OwnerAgencyId != agency) agencyId = existing.AgencyId;
                changed = existing.Text != text || existing.AgencyId != agencyId;
                if (existing.Text != text) existing.ChangedBy = player == existing.Player ? string.Empty : player;
                existing.Text = text;
                existing.AgencyId = agencyId;
                return MarkerRefusal.None;
            }

            // A change comes without a place, so it does not bring back a marker that somebody has removed.
            if (wanted.Body.Length == 0) return MarkerRefusal.Gone;
            if (wanted.Id == Guid.Empty || !IsPlace(wanted)) return MarkerRefusal.NoPlace;
            if (Markers.Count(m => m.Player == player) >= MaxPerPlayer) return MarkerRefusal.TooMany;
            if (Markers.Count >= MaxCount) return MarkerRefusal.ServerIsFull;

            var marker = wanted.Copy();
            marker.Text = text;
            marker.Player = player;
            marker.ChangedBy = string.Empty;
            marker.OwnerAgencyId = agency;
            marker.AgencyId = agencyId;
            Markers.Add(marker);
            changed = true;
            return MarkerRefusal.None;
        }

        /// <summary>
        /// Nobody sees the markers of an agency that is gone, and nobody could remove them.
        /// </summary>
        public void RemoveOfGoneAgencies(Func<Guid, bool> exists) => Markers.RemoveAll(m => m.AgencyId != Guid.Empty && !exists(m.AgencyId));

        public bool Remove(Guid id, Guid agency) => Markers.RemoveAll(m => m.Id == id && Sees(m, agency)) > 0;

        private static bool IsPlace(SharedMarker marker) => marker.Body.Length <= MaxBodyLength &&
            Math.Abs(marker.Latitude) <= 90 && Math.Abs(marker.Longitude) <= 360 && Math.Abs(marker.Altitude) < 1e15;

        /// <summary>
        /// One line that can be seen: no line breaks, and no characters that only change the direction or the look of the others.
        /// </summary>
        private static string Clean(string text)
        {
            var line = new StringBuilder(text.Length);
            foreach (var c in text)
                switch (char.GetUnicodeCategory(c))
                {
                    case UnicodeCategory.Control:
                    case UnicodeCategory.LineSeparator:
                    case UnicodeCategory.ParagraphSeparator:
                        line.Append(' ');
                        break;
                    case UnicodeCategory.Format:
                        break;
                    default:
                        line.Append(c);
                        break;
                }

            var clean = line.ToString().Trim();
            if (clean.Length <= MaxLength) return clean;
            return clean.Substring(0, char.IsHighSurrogate(clean[MaxLength - 1]) ? MaxLength - 1 : MaxLength).Trim();
        }
    }
}
