using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.VesselUtilities
{
    /// <summary>
    /// KSP docks two ports again only after they were a meter apart. But the vessel of another player can jump away and back for some
    /// frames, for example when its player takes it over. So the ports must stay apart for a second.
    /// </summary>
    public static class UndockedPorts
    {
        private const float SecondsApart = 1;

        private sealed class Pair
        {
            public uint One, Other;
            public float? ApartSince;
        }

        private static readonly List<Pair> Pairs = new List<Pair>();

        public static void Add(uint one, uint other)
        {
            Pairs.RemoveAll(p => p.One == one || p.Other == one || p.One == other || p.Other == other);
            Pairs.Add(new Pair { One = one, Other = other });
        }

        /// <summary>
        /// KSP asks for ports near a free one in each physics step
        /// </summary>
        public static bool MustStayApart(ModuleDockingNode port, ModuleDockingNode found)
        {
            var pair = Pairs.FirstOrDefault(p => p.One == port.part.flightID || p.Other == port.part.flightID);
            if (pair == null) return false;

            var other = FlightGlobals.FindPartByID(pair.One == port.part.flightID ? pair.Other : pair.One);
            var ports = other ? other.FindModulesImplementing<ModuleDockingNode>() : new List<ModuleDockingNode>();
            if (ports.Any(p => Vector3.Distance(p.nodeTransform.position, port.nodeTransform.position) <= port.minDistanceToReEngage))
                pair.ApartSince = null;
            else if (pair.ApartSince == null)
                pair.ApartSince = Time.time;
            else if (Time.time - pair.ApartSince.Value > SecondsApart)
                Pairs.Remove(pair);

            return found && found.part == other && Pairs.Contains(pair);
        }
    }
}
