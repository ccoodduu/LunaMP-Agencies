using LmpCommon.ModFile.Structure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.ModFile
{
    /// <summary>
    /// Decides which mods of a player everybody needs, and says what somebody else is missing. A mod is a folder in GameData, and the
    /// text of a mandatory part is the mod that it belongs to. See docs/design/same-mods.md
    /// </summary>
    public static class ModRequirements
    {
        /// <summary>
        /// These also add modules to parts, but only change what a player sees. The game works when some have FreeIva and others do not
        /// </summary>
        public static readonly ICollection<string> UpToEachPlayer = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "AstronomersVisualPack", "CollisionFXUpdated", "Deferred", "DistantObject", "EngineLightRelit", "EnvironmentalVisualEnhancements",
            "Firefly", "FireflyAPI", "FreeIva", "HUDReplacer", "KS3P", "Parallax", "Parallax_StockTextures", "PlanetShine", "PlumeParty", "RealPlume",
            "RealPlume-Stock", "ReentryParticleEffect", "ReStock", "ReStockWaterfallEffects", "RocketSoundEnhancement", "scatterer",
            "Shabby", "SigmaReplacements", "SmokeScreen", "StockScattererConfigs", "StockVisualEnhancements", "StockWaterfallEffects",
            "TexturesUnlimited", "TextureReplacer", "TUFX", "TundraExploration-Plumes", "VaporCones", "Waterfall", "WaterfallRestock", "ZTheme"
        };

        /// <summary>They change planets or buildings, not parts</summary>
        private static readonly ICollection<string> ChangeTheWorld = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "KerbalKonstructs", "Kopernicus" };

        private const string PatchesParts = "ModuleManager";
        private const string BeforeVersion = "Version: ";

        /// <param name="path">A plugin or part, relative to GameData. A plugin directly in GameData is a mod of its own</param>
        public static string ModOf(string path) => path.IndexOf('/') >= 0 ? path.Split('/')[0] : path.Split('.')[0];

        /// <param name="mods">The mods of a player: what changes parts is mandatory, the other plugins are optional</param>
        /// <param name="required">Mods that the host wants for everybody</param>
        /// <param name="optional">Mods that the host leaves to each player</param>
        /// <returns>Every mod, and whether everybody needs it</returns>
        public static SortedDictionary<string, bool> Decide(ModControlStructure mods, ICollection<string> required, ICollection<string> optional)
        {
            var changesParts = new HashSet<string>(mods.MandatoryParts.Select(p => p.Text).Concat(mods.MandatoryPlugins.Select(p => ModOf(p.FilePath))),
                StringComparer.OrdinalIgnoreCase);
            var decided = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in changesParts.Concat(mods.OptionalPlugins.Select(p => ModOf(p.FilePath))))
                decided[mod] = Contains(required, mod) || !Contains(optional, mod) && !UpToEachPlayer.Contains(mod) && (changesParts.Contains(mod) || ChangeTheWorld.Contains(mod));

            if (decided.ContainsKey(PatchesParts) && !Contains(optional, PatchesParts) && decided.ContainsValue(true)) decided[PatchesParts] = true;
            return decided;
        }

        private static bool Contains(IEnumerable<string> names, string mod) => names.Contains(mod, StringComparer.OrdinalIgnoreCase);

        /// <summary>Writes the mods of a player into the mod control of the server. What the host wrote there about DLCs and forbidden plugins stays.</summary>
        public static void Apply(ModControlStructure control, ModControlStructure mods, IDictionary<string, bool> decided)
        {
            var plugins = mods.MandatoryPlugins.Concat(mods.OptionalPlugins).ToList();
            control.MandatoryPlugins = plugins.Where(p => decided[ModOf(p.FilePath)]).ToList();
            control.OptionalPlugins = plugins.Where(p => !decided[ModOf(p.FilePath)]).ToList();
            foreach (var plugin in control.OptionalPlugins) plugin.Sha = null;
            control.MandatoryParts = mods.MandatoryParts.Where(p => decided[p.Text]).ToList();

            var stock = new ModControlStructure();
            stock.SetDefaultAllowedParts();
            stock.SetDefaultAllowedResources();
            control.AllowedParts = stock.AllowedParts.Union(mods.AllowedParts).ToList();
            control.AllowedResources = stock.AllowedResources.Union(mods.AllowedResources).ToList();
        }

        /// <summary>One line for each mod that is missing or another one than on the server</summary>
        /// <param name="needed">What the server demands</param>
        /// <param name="missingPlugins">The mandatory plugins that are not installed</param>
        /// <param name="otherPlugins">The mandatory plugins that are installed as another file, and the version of that file</param>
        /// <param name="missingParts">The mandatory parts that are not installed</param>
        public static List<string> Problems(ModControlStructure needed, ICollection<DllFile> missingPlugins, IDictionary<DllFile, string> otherPlugins,
            ICollection<MandatoryPart> missingParts)
        {
            var mods = needed.MandatoryParts.Select(p => p.Text ?? "").Concat(needed.MandatoryPlugins.Select(p => ModOf(p.FilePath)))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            return mods.SelectMany(mod => ProblemsOf(mod, needed, missingPlugins, otherPlugins, missingParts)).ToList();
        }

        private static IEnumerable<string> ProblemsOf(string mod, ModControlStructure needed, ICollection<DllFile> missingPlugins,
            IDictionary<DllFile, string> otherPlugins, ICollection<MandatoryPart> missingParts)
        {
            bool IsOf(string other) => string.Equals(mod, other ?? "", StringComparison.OrdinalIgnoreCase);
            var plugins = needed.MandatoryPlugins.Where(p => IsOf(ModOf(p.FilePath))).ToList();
            var parts = needed.MandatoryParts.Where(p => IsOf(p.Text)).ToList();
            var noPlugins = plugins.Where(missingPlugins.Contains).ToList();
            var noParts = parts.Where(missingParts.Contains).Select(p => p.PartName).ToList();
            if (mod != "" && noPlugins.Count == plugins.Count && noParts.Count == parts.Count)
            {
                yield return $"{mod} is missing";
                yield break;
            }

            var others = plugins.Where(otherPlugins.ContainsKey).ToList();
            var versions = others.Select(p => (Needed: VersionOf(p.Text), Installed: otherPlugins[p])).FirstOrDefault(v => v.Needed != null && v.Needed != v.Installed);
            if (versions.Needed != null) yield return $"{mod}: this server has version {versions.Needed}, you have {versions.Installed}";
            else if (others.Count > 0) yield return $"{mod}: you have another file {string.Join(", ", others.Select(p => p.FilePath).ToArray())}";
            if (noPlugins.Count > 0) yield return $"{mod}: the file {string.Join(", ", noPlugins.Select(p => p.FilePath).ToArray())} is missing";
            if (noParts.Count > 0)
                yield return $"{(mod == "" ? "" : mod + ": ")}{noParts.Count} part{(noParts.Count > 1 ? "s are" : " is")} missing ({string.Join(", ", noParts.Take(3).ToArray())}{(noParts.Count > 3 ? ", ..." : "")})";
        }

        public static string Describe(string plugin, string version) => $"{plugin}. {BeforeVersion}{version}";

        private static string VersionOf(string text)
        {
            var start = text?.IndexOf(BeforeVersion, StringComparison.Ordinal) ?? -1;
            return start < 0 ? null : text.Substring(start + BeforeVersion.Length);
        }
    }
}
