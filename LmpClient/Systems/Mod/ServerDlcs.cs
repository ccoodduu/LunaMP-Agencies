using Expansions;
using LmpCommon.Dlc;
using LmpCommon.Enums;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.Mod
{
    /// <summary>
    /// The DLCs that the server plays with. A player who misses one cannot join, as others would use its parts. Nobody uses the
    /// parts, suits and launch sites of the other DLCs, as somebody may not have them. See docs/design/dlc.md.
    /// </summary>
    public static class ServerDlcs
    {
        private static KspDlc _included = KspDlc.All;

        public static KspDlc Excluded => MainSystem.NetworkState >= ClientState.Connected ? KspDlc.All & ~_included : KspDlc.None;

        public static KspDlc Installed =>
            DlcRules.FromFolders(new[] { "MakingHistory", "Serenity" }.Where(ExpansionsLoader.IsExpansionInstalled));

        /// <summary>
        /// Returns the DLCs that the player misses
        /// </summary>
        public static KspDlc Join(KspDlc included)
        {
            _included = included;
            return included & ~Installed;
        }

        public static bool IsExcluded(AvailablePart part) => part != null && (DlcRules.OfPart(part.partUrl) & Excluded) != 0;

        /// <summary>
        /// The excluded parts of a craft file, also those stored in a container
        /// </summary>
        public static IEnumerable<string> ExcludedParts(ConfigNode craft, IEnumerable<string> partNames) =>
            partNames.Concat(StoredParts(craft)).Distinct().Where(name => IsExcluded(PartLoader.getPartInfoByName(name)));

        private static IEnumerable<string> StoredParts(ConfigNode node) => node.GetNodes().SelectMany(child =>
            child.name == "STOREDPART" ? new[] { child.GetValue("partName") } : StoredParts(child));
    }
}
