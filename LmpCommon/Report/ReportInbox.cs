using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LmpCommon.Report
{
    /// <summary>
    /// Puts together the parts of a report that arrive in pieces, and knows whose part is missing. Not for several threads at once.
    /// </summary>
    public class ReportInbox
    {
        /// <summary>
        /// Instead of the name of a player
        /// </summary>
        public const string Server = "";

        private class Part
        {
            public ReportPartState State;
            public int Count, Received;
            public double LastNews;
            public readonly List<byte[]> Pieces = new List<byte[]>();
        }

        private readonly Dictionary<string, Part> _parts;
        private readonly double _began;
        private readonly bool _keep;

        /// <param name="owners">Whose parts will come</param>
        /// <param name="now">In seconds, of any clock that never goes back</param>
        /// <param name="keep">False for the server when it only passes the pieces on</param>
        public ReportInbox(IEnumerable<string> owners, double now, bool keep = true)
        {
            _parts = owners.Distinct().ToDictionary(o => o, o => new Part { LastNews = now });
            _began = now;
            _keep = keep;
        }

        public IEnumerable<string> Owners => _parts.Keys;
        public ReportPartState StateOf(string owner) => _parts[owner].State;

        /// <summary>
        /// From 0 to 1
        /// </summary>
        public double Progress(string owner)
        {
            var part = _parts[owner];
            return part.State == ReportPartState.Complete ? 1 : part.Count == 0 ? 0 : (double)part.Received / part.Count;
        }

        public static IEnumerable<byte[]> Split(byte[] part)
        {
            for (var from = 0; from < part.Length; from += ReportRules.PieceBytes)
            {
                var piece = new byte[Math.Min(ReportRules.PieceBytes, part.Length - from)];
                Buffer.BlockCopy(part, from, piece, 0, piece.Length);
                yield return piece;
            }
        }

        public static int PiecesOf(byte[] part) => (part.Length + ReportRules.PieceBytes - 1) / ReportRules.PieceBytes;

        /// <summary>
        /// Whether the piece belongs to this report. One that does not fit ends the part: whoever sends it is not one of our games.
        /// </summary>
        public bool Take(string owner, int number, int count, byte[] piece, double now)
        {
            if (!_parts.TryGetValue(owner, out var part) || part.State != ReportPartState.Coming) return false;

            var fits = number == part.Received && number < count && count <= ReportRules.PartBytes / ReportRules.PieceBytes &&
                       (part.Received == 0 || count == part.Count) && piece.Length > 0 && piece.Length <= ReportRules.PieceBytes;
            if (!fits)
            {
                End(owner, ReportPartState.Silent);
                return false;
            }

            part.Count = count;
            part.Received++;
            part.LastNews = now;
            if (_keep) part.Pieces.Add(piece);
            if (part.Received == count) part.State = ReportPartState.Complete;
            return true;
        }

        /// <summary>
        /// Nothing more will come from there
        /// </summary>
        public bool End(string owner, ReportPartState state)
        {
            if (!_parts.TryGetValue(owner, out var part) || part.State != ReportPartState.Coming) return false;
            part.State = state;
            part.Pieces.Clear();
            return true;
        }

        /// <summary>
        /// Everything is there, or it makes no sense to wait any longer
        /// </summary>
        public bool IsOver(double now)
        {
            var isTooLate = now - _began > ReportRules.MostSeconds;
            foreach (var owner in Owners.Where(o => isTooLate || now - _parts[o].LastNews > ReportRules.SilentSeconds).ToArray()) End(owner, ReportPartState.Silent);
            return _parts.Values.All(p => p.State != ReportPartState.Coming);
        }

        /// <summary>
        /// Null when it is not complete
        /// </summary>
        public byte[] PartOf(string owner)
        {
            var part = _parts[owner];
            if (part.State != ReportPartState.Complete) return null;
            using (var whole = new MemoryStream())
            {
                foreach (var piece in part.Pieces) whole.Write(piece, 0, piece.Length);
                return whole.ToArray();
            }
        }
    }
}
