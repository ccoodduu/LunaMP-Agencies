using LmpCommon.ModFile.Structure;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.ModFile
{
    /// <summary>
    /// Decides which mods of a player everybody needs, and says what somebody else is missing. A mod is a folder in GameData.
    /// See docs/design/same-mods.md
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
        private static readonly ICollection<string> ChangeTheWorld = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "KerbalKonstructs", "CustomPreLaunchChecks", "Kopernicus" };

        private const string PatchesParts = "ModuleManager";
        private const string BeforeVersion = "Version: ";

        /// <param name="path">A plugin or part, relative to GameData. A plugin directly in GameData is a mod of its own</param>
        public static string ModOf(string path) => path.IndexOf('/') >= 0 ? path.Split('/')[0] : path.Split('.')[0];

        /// <param name="control">What the server demands so far. What it demands stays required</param>
        /// <param name="mods">The mods of a player: what changes parts is mandatory, the other plugins are optional</param>
        /// <param name="required">Mods that the host wants for everybody</param>
        /// <param name="optional">Mods that the host leaves to each player</param>
        /// <returns>Every mod, and whether everybody needs it</returns>
        public static SortedDictionary<string, bool> Decide(ModControlStructure control, ModControlStructure mods, ICollection<string> required, ICollection<string> optional)
        {
            var demanded = DemandedMods(control);
            var changesParts = DemandedMods(mods);
            var decided = new SortedDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in InstalledMods(mods).Concat(demanded))
                decided[mod] = Contains(required, mod) || !Contains(optional, mod) &&
                    (demanded.Contains(mod) || !UpToEachPlayer.Contains(mod) && (changesParts.Contains(mod) || ChangeTheWorld.Contains(mod)));

            if (decided.ContainsKey(PatchesParts) && !Contains(optional, PatchesParts) && decided.ContainsValue(true)) decided[PatchesParts] = true;
            return decided;
        }

        public static HashSet<string> InstalledMods(ModControlStructure mods)
        {
            var installed = DemandedMods(mods);
            installed.UnionWith(mods.OptionalPlugins.Select(p => ModOf(p.FilePath)));
            return installed;
        }

        private static HashSet<string> DemandedMods(ModControlStructure control) => new HashSet<string>(
            control.MandatoryParts.Select(p => p.Mod).Where(mod => !string.IsNullOrEmpty(mod)).Concat(control.MandatoryPlugins.Select(p => ModOf(p.FilePath))),
            StringComparer.OrdinalIgnoreCase);

        private static bool Contains(IEnumerable<string> names, string mod) => names.Contains(mod, StringComparer.OrdinalIgnoreCase);

        private static bool SameFile(DllFile one, DllFile other) => string.Equals(one.FilePath, other.FilePath, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Writes the mods of a player into the mod control of the server. The entries of other mods stay, and so does what the host
        /// wrote: links, plugins that may have any version, stock parts that are not allowed.
        /// </summary>
        public static void Apply(ModControlStructure control, ModControlStructure mods, IDictionary<string, bool> decided)
        {
            var installed = InstalledMods(mods);
            var plugins = mods.MandatoryPlugins.Concat(mods.OptionalPlugins).ToList();
            var mandatory = control.MandatoryPlugins.Where(p => decided[ModOf(p.FilePath)] && !installed.Contains(ModOf(p.FilePath)))
                .Concat(plugins.Where(p => decided[ModOf(p.FilePath)]).Select(p => Renew(control.MandatoryPlugins.FirstOrDefault(old => SameFile(old, p)), p))).ToList();
            var optional = control.OptionalPlugins.Concat(control.MandatoryPlugins).Concat(plugins.Select(p => new DllFile { FilePath = p.FilePath, Text = p.Text }))
                .Where(p => !mandatory.Any(m => SameFile(m, p))).GroupBy(p => p.FilePath, StringComparer.OrdinalIgnoreCase).Select(same => same.First()).ToList();

            var oldParts = control.MandatoryParts.Where(p => !string.IsNullOrEmpty(p.Mod)).ToList();
            var goneParts = oldParts.Where(p => installed.Contains(p.Mod) || !decided[p.Mod]).ToList();
            var forbiddenParts = oldParts.Select(p => p.PartName).Except(control.AllowedParts).ToList();
            var keptParts = control.MandatoryParts.Except(goneParts).ToList();
            var newParts = mods.MandatoryParts.Where(p => decided[p.Mod] && !keptParts.Any(old => old.PartName == p.PartName));

            var allowedNow = mods.MandatoryParts.Select(p => p.PartName).Except(forbiddenParts).ToList();
            control.AllowedParts = control.AllowedParts.Except(goneParts.Select(p => p.PartName).Except(allowedNow)).Union(allowedNow).ToList();
            control.MandatoryParts = keptParts.Concat(newParts).ToList();
            control.MandatoryPlugins = mandatory;
            control.OptionalPlugins = optional;

            var stock = new ModControlStructure();
            stock.SetDefaultAllowedResources();
            control.AllowedResources = control.AllowedResources.Union(mods.AllowedResources.Except(stock.AllowedResources)).ToList();
        }

        /// <summary>A host who wrote no hash accepts every version of the file.</summary>
        private static DllFile Renew(DllFile old, DllFile installed)
        {
            if (old == null) return installed;
            if (string.IsNullOrEmpty(old.Sha)) return old;
            return new DllFile { FilePath = installed.FilePath, Sha = installed.Sha, Text = installed.Text, Link = old.Link };
        }

        /// <summary>One line for each mod that is missing or another one than on the server</summary>
        /// <param name="needed">What the server demands</param>
        /// <param name="missingPlugins">The mandatory plugins that are not installed</param>
        /// <param name="otherPlugins">The mandatory plugins that are installed as another file, and the version of that file</param>
        /// <param name="missingParts">The mandatory parts that are not installed</param>
        /// <param name="text">In the language of the player</param>
        public static List<string> Problems(ModControlStructure needed, ICollection<DllFile> missingPlugins, IDictionary<DllFile, string> otherPlugins,
            ICollection<MandatoryPart> missingParts, ModProblemText text)
        {
            var mods = needed.MandatoryParts.Select(p => p.Mod ?? "").Concat(needed.MandatoryPlugins.Select(p => ModOf(p.FilePath)))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            return mods.SelectMany(mod => ProblemsOf(mod, needed, missingPlugins, otherPlugins, missingParts, text)).ToList();
        }

        private static IEnumerable<string> ProblemsOf(string mod, ModControlStructure needed, ICollection<DllFile> missingPlugins,
            IDictionary<DllFile, string> otherPlugins, ICollection<MandatoryPart> missingParts, ModProblemText text)
        {
            bool IsOf(string other) => string.Equals(mod, other ?? "", StringComparison.OrdinalIgnoreCase);
            var plugins = needed.MandatoryPlugins.Where(p => IsOf(ModOf(p.FilePath))).ToList();
            var parts = needed.MandatoryParts.Where(p => IsOf(p.Mod)).ToList();
            var noPlugins = plugins.Where(missingPlugins.Contains).ToList();
            var noParts = parts.Where(missingParts.Contains).Select(p => p.PartName).ToList();
            if (mod != "" && noPlugins.Count == plugins.Count && noParts.Count == parts.Count)
            {
                yield return string.Format(text.IsMissing, mod);
                yield break;
            }

            var others = plugins.Where(otherPlugins.ContainsKey).ToList();
            var versions = others.Select(p => (Needed: VersionOf(p.Text), Installed: otherPlugins[p])).FirstOrDefault(v => v.Needed != null && v.Needed != v.Installed);
            if (versions.Needed != null) yield return string.Format(text.OtherVersion, mod, versions.Needed, versions.Installed);
            else if (others.Count > 0) yield return string.Format(text.OtherFile, mod, string.Join(", ", others.Select(p => p.FilePath).ToArray()));
            if (noPlugins.Count > 0) yield return string.Format(text.FileIsMissing, mod, string.Join(", ", noPlugins.Select(p => p.FilePath).ToArray()));
            if (noParts.Count == 0) yield break;
            var names = string.Join(", ", noParts.Take(3).ToArray()) + (noParts.Count > 3 ? ", ..." : "");
            yield return (mod == "" ? "" : mod + ": ") + string.Format(noParts.Count > 1 ? text.PartsAreMissing : text.PartIsMissing, noParts.Count, names);
        }

        public static string Describe(string plugin, string version) => $"{plugin}. {BeforeVersion}{version}";

        private static string VersionOf(string text)
        {
            var start = text?.IndexOf(BeforeVersion, StringComparison.Ordinal) ?? -1;
            return start < 0 ? null : text.Substring(start + BeforeVersion.Length);
        }
    }

    /// <summary>
    /// What a player is told. {0} is the mod, or the number of parts before their names.
    /// </summary>
    public class ModProblemText
    {
        public string IsMissing { get; set; } = "{0} is missing";
        public string OtherVersion { get; set; } = "{0}: this server has version {1}, you have {2}";
        public string OtherFile { get; set; } = "{0}: you have another file {1}";
        public string FileIsMissing { get; set; } = "{0}: the file {1} is missing";
        public string PartIsMissing { get; set; } = "1 part is missing ({1})";
        public string PartsAreMissing { get; set; } = "{0} parts are missing ({1})";
    }
}
