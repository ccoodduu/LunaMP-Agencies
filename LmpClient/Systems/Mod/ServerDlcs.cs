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
        /// The excluded parts of a craft, also those stored in a container or carried by the crew
        /// </summary>
        public static IEnumerable<string> ExcludedParts(ConfigNode craft, IEnumerable<string> partNames, VesselCrewManifest crew) =>
            partNames.Concat(StoredParts(craft)).Concat(CarriedParts(crew)).Where(name => !string.IsNullOrEmpty(name)).Distinct()
                .Where(name => IsExcluded(PartLoader.getPartInfoByName(name)));

        /// <summary>
        /// KSP still reads the two older ways to store a part
        /// </summary>
        private static IEnumerable<string> StoredParts(ConfigNode node)
        {
            foreach (var child in node.GetNodes())
            {
                if (child.name == "STOREDPART") yield return child.GetValue("partName");
                if (node.name == "STOREDPARTS" && child.name == "PART") yield return child.GetValue("name");
                if (child.name == "MODULE" && child.GetValue("name") == nameof(ModuleInventoryPart))
                    foreach (var name in (child.GetValue("inventory") ?? "").Split(',')) yield return name.Trim();
                foreach (var name in StoredParts(child)) yield return name;
            }
        }

        private static IEnumerable<string> CarriedParts(VesselCrewManifest crew) =>
            (crew?.GetAllCrew(false) ?? new List<ProtoCrewMember>()).Where(kerbal => kerbal?.KerbalInventoryModule?.storedParts != null)
                .SelectMany(kerbal => kerbal.KerbalInventoryModule.storedParts.Values).Select(part => part?.partName);
    }
}
