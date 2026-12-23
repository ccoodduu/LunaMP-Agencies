using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Craft
{
    /// <summary>
    /// KSP destroys the craft in the editor before it reads the new one, and stops in the middle at the first fault.
    /// </summary>
    public static class CraftCheck
    {
        public static bool HasParts(string craft) => !string.IsNullOrEmpty(craft) && CraftNode.Parse(craft).Nodes.Any(n => n.Name == CraftParts.Part);

        /// <summary>Name and number of each part</summary>
        public static HashSet<string> PartsOf(string craft) => new HashSet<string>(new CraftParts(CraftNode.Parse(craft)).Order);

        /// <summary>For example mk1pod.v2 for mk1pod.v2_4294466236</summary>
        public static string PartName(string id) => id.Substring(0, Math.Max(0, id.LastIndexOf('_')));

        /// <summary>
        /// Why KSP could not load the craft, or null
        /// </summary>
        /// <param name="isKnown">Whether our game has the part with this name</param>
        public static string FindFault(string craft, Func<string, bool> isKnown)
        {
            CraftParts parts;
            CraftNode node;
            try
            {
                node = CraftNode.Parse(craft);
                parts = new CraftParts(node);
                foreach (var id in parts.Order) parts.PlaceOf(id);
            }
            catch (FormatException e)
            {
                return e.Message;
            }

            if (parts.Order.Count == 0) return "it has no parts";

            if (CraftFields.FindFault(node) is string value) return $"{value} means nothing";

            var unknown = parts.Order.Select(PartName).Distinct().Where(name => !isKnown(name)).ToArray();
            if (unknown.Length > 0) return $"your game does not have {string.Join(", ", unknown)}";

            // KSP looks for a part by its number only.
            var numbers = new HashSet<uint>();
            foreach (var id in parts.Order)
                if (!uint.TryParse(id.Substring(id.LastIndexOf('_') + 1), out var number) || !numbers.Add(number)) return $"the number of {id} is wrong";

            if (parts.Order.SelectMany(id => parts.Nodes[id].All(CraftParts.Link).Concat(parts.Nodes[id].All(CraftParts.Symmetry))).FirstOrDefault(id => !parts.Has(id))
                is string missing) return $"{missing} is missing";

            return parts.Root != null && parts.Order.Sum(id => parts.Nodes[id].All(CraftParts.Link).Count()) == parts.Order.Count - 1 && parts.Branch(parts.Root).Count() == parts.Order.Count
                ? null : "its parts do not hang together";
        }
    }
}
