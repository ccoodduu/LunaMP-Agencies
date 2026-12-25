using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Logbook
{
    /// <summary>
    /// The science that a ready ship needs. What the agency researched for it already counts as well, so nothing is lost when somebody spends it.
    /// </summary>
    public static class FirstScience
    {
        public static bool IsNeeded => HighLogic.CurrentGame != null && HighLogic.CurrentGame.Mode != Game.Modes.SANDBOX && ResearchAndDevelopment.Instance != null;

        /// <summary>
        /// How much the agency has, and how much the technologies of the ship cost with all that come before them
        /// </summary>
        public static void Look(string ship, out float has, out float needs)
        {
            var technologies = For(ship);
            needs = technologies.Sum(Cost);
            has = Mathf.Min(needs, technologies.Where(IsResearched).Sum(Cost) + ResearchAndDevelopment.Instance.Science);
        }

        /// <summary>
        /// What the technologies cost that are not researched yet
        /// </summary>
        public static float Missing(string ship) => For(ship).Where(n => !IsResearched(n)).Sum(Cost);

        private static HashSet<ProtoRDNode> For(string ship)
        {
            var technologies = new HashSet<ProtoRDNode>();
            var tree = AssetBase.RnDTechTree.GetTreeNodes();
            foreach (var technology in ReadyShips.Technologies(ship)) Add(tree.FirstOrDefault(n => n.tech.techID == technology), technologies);
            return technologies;
        }

        private static void Add(ProtoRDNode node, HashSet<ProtoRDNode> technologies)
        {
            if (node == null || !technologies.Add(node) || node.parents.Count == 0) return;
            if (!node.AnyParentToUnlock) node.parents.ForEach(p => Add(p, technologies));
            else if (!node.parents.Any(technologies.Contains)) Add(node.parents.OrderByDescending(IsResearched).ThenBy(CostWithParents).First(), technologies);
        }

        private static float CostWithParents(ProtoRDNode node)
        {
            var technologies = new HashSet<ProtoRDNode>();
            Add(node, technologies);
            return technologies.Sum(Cost);
        }

        private static float Cost(ProtoRDNode node) => node.tech.scienceCost;

        private static bool IsResearched(ProtoRDNode node) => ResearchAndDevelopment.GetTechnologyState(node.tech.techID) == RDTech.State.Available;
    }
}
