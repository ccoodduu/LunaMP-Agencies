using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Logbook
{
    /// <summary>
    /// The science that a ready ship needs. What the agency researched for it already counts as well, so nothing is lost when somebody spends it.
    /// </summary>
    public static class ShipScience
    {
        public static bool IsNeeded => HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.SANDBOX && ResearchAndDevelopment.Instance != null;

        /// <summary>
        /// How much the agency has, and how much the technologies of the ship cost with all that come before them. False when that is not known.
        /// </summary>
        public static bool Look(string ship, out float has, out float needs)
        {
            var technologies = For(ship);
            needs = technologies.Sum(Cost);
            has = Mathf.Min(needs, technologies.Where(IsResearched).Sum(Cost) + ResearchAndDevelopment.Instance.Science);
            return technologies.Count > 0;
        }

        /// <summary>
        /// What is not researched yet, in an order in which it can be
        /// </summary>
        public static List<ProtoRDNode> Missing(string ship) => For(ship).Where(n => !IsResearched(n)).OrderBy(CostWithParents).ToList();

        public static float Cost(ProtoRDNode node) => node.tech.scienceCost;

        /// <summary>
        /// Nothing when the ship is not installed, or when a mod has another tree
        /// </summary>
        private static HashSet<ProtoRDNode> For(string ship)
        {
            var technologies = new HashSet<ProtoRDNode>();
            var tree = AssetBase.RnDTechTree.GetTreeNodes().ToDictionary(n => n.tech.techID);
            foreach (var technology in ReadyShips.Technologies(ship))
            {
                if (!tree.TryGetValue(technology, out var node)) return new HashSet<ProtoRDNode>();
                Add(node, technologies);
            }

            return technologies;
        }

        private static void Add(ProtoRDNode node, HashSet<ProtoRDNode> technologies)
        {
            if (!technologies.Add(node) || node.parents.Count == 0) return;
            if (!node.AnyParentToUnlock) node.parents.ForEach(p => Add(p, technologies));
            else if (!node.parents.Any(technologies.Contains)) Add(node.parents.OrderByDescending(IsResearched).ThenBy(CostWithParents).First(), technologies);
        }

        private static float CostWithParents(ProtoRDNode node)
        {
            var technologies = new HashSet<ProtoRDNode>();
            Add(node, technologies);
            return technologies.Sum(Cost);
        }

        private static bool IsResearched(ProtoRDNode node) => ResearchAndDevelopment.GetTechnologyState(node.tech.techID) == RDTech.State.Available;
    }
}
