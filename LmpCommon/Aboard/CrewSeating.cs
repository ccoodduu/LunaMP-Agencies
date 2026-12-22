using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Aboard
{
    public struct CrewSeat
    {
        public CrewSeat(uint part, int index)
        {
            Part = part;
            Index = index;
        }

        public uint Part { get; }

        /// <summary>
        /// -1 when KSP has not chosen a seat yet
        /// </summary>
        public int Index { get; }

        public bool SameAs(CrewSeat other) => Part == other.Part && (Index == other.Index || Index == -1 || other.Index == -1);
    }

    public struct CrewChange
    {
        public CrewChange(string kerbal, CrewSeat? seat)
        {
            Kerbal = kerbal;
            Seat = seat;
        }

        public string Kerbal { get; }

        /// <summary>
        /// Null when the kerbal leaves the vessel
        /// </summary>
        public CrewSeat? Seat { get; }
    }

    public static class CrewSeating
    {
        /// <summary>
        /// What to change so the crew of a vessel sits as in a received vessel. Those who leave come first, so their seats are free.
        /// A kerbal that stays keeps its seat, and the kerbal of this player also stays aboard: the received vessel can be older than
        /// the last move of a player.
        /// </summary>
        public static List<CrewChange> Changes(IDictionary<string, CrewSeat> now, IDictionary<string, CrewSeat> received, string ownKerbal,
            Func<string, bool> stays)
        {
            var changes = new List<CrewChange>();
            foreach (var kerbal in now.Keys)
                if (!received.ContainsKey(kerbal) && kerbal != ownKerbal)
                    changes.Add(new CrewChange(kerbal, null));

            foreach (var wanted in received)
                if (!now.TryGetValue(wanted.Key, out var seat) || !seat.SameAs(wanted.Value) && !stays(wanted.Key))
                    changes.Add(new CrewChange(wanted.Key, wanted.Value));

            return changes;
        }

        /// <summary>
        /// The seat numbers of the crew of a part, with -1 for a seat that does not exist or that another one already has
        /// </summary>
        public static int[] PossibleSeats(IEnumerable<int> seats, int count)
        {
            var taken = new HashSet<int>();
            return seats.Select(s => s >= 0 && s < count && taken.Add(s) ? s : -1).ToArray();
        }

        /// <summary>
        /// Whether a kerbal from another part fits in a part. When the part is full, one that does not stay changes places with it.
        /// </summary>
        /// <param name="crew">Who is in the part. The first one that does not stay is the one that changes places</param>
        public static bool Fits(IReadOnlyCollection<string> crew, int capacity, Func<string, bool> stays, out string changesPlaces)
        {
            var isFull = crew.Count >= capacity;
            changesPlaces = isFull ? crew.FirstOrDefault(k => !stays(k)) : null;
            return !isFull || changesPlaces != null;
        }
    }
}
