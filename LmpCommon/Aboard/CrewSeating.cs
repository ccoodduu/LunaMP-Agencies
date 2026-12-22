using System;
using System.Collections.Generic;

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
        /// A kerbal that is a player stays where that player says, and the kerbal of this player also stays aboard: the received
        /// vessel can be older than the last move.
        /// </summary>
        public static List<CrewChange> Changes(IDictionary<string, CrewSeat> now, IDictionary<string, CrewSeat> received, string ownKerbal,
            Func<string, bool> isPlayer)
        {
            var changes = new List<CrewChange>();
            foreach (var kerbal in now.Keys)
                if (!received.ContainsKey(kerbal) && kerbal != ownKerbal)
                    changes.Add(new CrewChange(kerbal, null));

            foreach (var wanted in received)
                if (!now.TryGetValue(wanted.Key, out var seat) || !seat.SameAs(wanted.Value) && !isPlayer(wanted.Key))
                    changes.Add(new CrewChange(wanted.Key, wanted.Value));

            return changes;
        }
    }
}
