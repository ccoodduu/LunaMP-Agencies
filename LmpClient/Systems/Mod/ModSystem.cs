using Expansions;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Utilities;
using LmpCommon;
using LmpCommon.ModFile;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;

namespace LmpClient.Systems.Mod
{
    public class ModSystem : System<ModSystem>
    {
        #region Fields & properties

        public Dictionary<string, string> DllList { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool ModControl { get; set; } = true;

        public ModControlStructure ModControlData { get; set; }
        public List<string> AllowedParts { get; set; } = new List<string>();
        public List<string> AllowedResources { get; set; } = new List<string>();

        public List<string> MissingExpansions { get; } = new List<string>();
        public List<ForbiddenDllFile> ForbiddenFilesFound { get; } = new List<ForbiddenDllFile>();
        public List<string> NonListedFilesFound { get; } = new List<string>();
        public List<DllFile> MandatoryFilesNotFound { get; } = new List<DllFile>();
        public List<DllFile> MandatoryFilesDifferentSha { get; } = new List<DllFile>();
        public List<MandatoryPart> MandatoryPartsNotFound { get; } = new List<MandatoryPart>();

        /// <summary>For each mod what is missing or different, for the player to read</summary>
        public List<string> Problems { get; } = new List<string>();

        public ModFileHandler ModFileHandler { get; } = new ModFileHandler();

        private static readonly FieldInfo ExpansionsInfo = typeof(ExpansionsLoader).GetField("expansionsInfo", BindingFlags.NonPublic | BindingFlags.Static);

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(ModSystem);

        protected override void OnDisabled()
        {
            base.OnDisabled();
            Clear();
        }

        public override int ExecutionOrder => int.MinValue + 1;

        #endregion

        #region Public methods

        public void Clear()
        {
            ModControl = true;

            AllowedParts.Clear();
            AllowedResources.Clear();
            MissingExpansions.Clear();
            ForbiddenFilesFound.Clear();
            NonListedFilesFound.Clear();
            MandatoryFilesNotFound.Clear();
            MandatoryFilesDifferentSha.Clear();
            MandatoryPartsNotFound.Clear();
            Problems.Clear();

            ModControlData = null;
        }

        public void BuildDllFileList()
        {
            DllList.Clear();

            foreach (var modFile in GetModFiles())
            {
                var fileHash = Common.CalculateSha256FileHash(modFile);
                DllList.Add(GetRelativePath(modFile), fileHash);
            }
        }

        /// <summary>
        /// What this player has installed, for a server that wants the same for everybody. All that changes parts is mandatory.
        /// </summary>
        public ModControlStructure DescribeMods()
        {
            var changesParts = new HashSet<string>(PartLoader.LoadedPartsList.Where(p => p.partPrefab != null)
                .SelectMany(p => p.partPrefab.Modules.Cast<PartModule>()).Select(m => m.GetType().Assembly).Distinct()
                .Select(assembly => AssemblyLoader.loadedAssemblies.FirstOrDefault(a => a.assembly == assembly)?.path)
                .Where(path => path != null && path.ToLowerInvariant().Contains("gamedata")).Select(GetRelativePath));

            var mods = new ModControlStructure();
            foreach (var modFile in GetModFiles())
            {
                (changesParts.Contains(GetRelativePath(modFile)) ? mods.MandatoryPlugins : mods.OptionalPlugins).Add(new DllFile
                {
                    FilePath = GetPathInGameData(modFile),
                    Sha = Common.CalculateSha256FileHash(modFile),
                    Text = ModRequirements.Describe(Path.GetFileNameWithoutExtension(modFile), GetVersion(modFile))
                });
            }

            mods.MandatoryParts.AddRange(PartLoader.LoadedPartsList.Select(p => new MandatoryPart { PartName = p.name, Mod = ModRequirements.ModOf(p.partUrl ?? "") })
                .Where(p => p.Mod != "" && !p.Mod.StartsWith("Squad", StringComparison.OrdinalIgnoreCase)));
            mods.AllowedParts.AddRange(PartLoader.LoadedPartsList.Select(p => p.name));
            mods.AllowedResources.AddRange(PartResourceLibrary.Instance.resourceDefinitions.Cast<PartResourceDefinition>().Select(r => r.name));
            return mods;
        }

        private static string GetVersion(string file) => FileVersionInfo.GetVersionInfo(file).FileVersion;

        /// <param name="path">A plugin, relative to GameData</param>
        public string GetInstalledVersion(string path) =>
            GetVersion(GetModFiles().First(file => string.Equals(GetPathInGameData(file), path, StringComparison.OrdinalIgnoreCase)));

        /// <summary>
        /// Everything in GameData, for a report. Mods without a plugin are only a name.
        /// </summary>
        public IEnumerable<string> ListMods()
        {
            foreach (var folder in Directory.GetDirectories(CommonUtil.CombinePaths(MainSystem.KspPath, "GameData"))) yield return Path.GetFileName(folder);
            foreach (var plugin in GetModFiles())
                yield return $"{GetPathInGameData(plugin)}, version {GetVersion(plugin)}, {(DllList.TryGetValue(GetRelativePath(plugin), out var sha) ? sha : "changed since the start")}";
            yield return $"DLC: {string.Join(", ", (GetInstalledExpansions() ?? new List<string>()).ToArray())}";
        }

        public void GenerateModControlFile(bool appendSha)
        {
            var modCtrlStructure = new ModControlStructure
            {
                RequiredExpansions = GetInstalledExpansions()
            };

            modCtrlStructure.AllowedParts.AddRange(PartLoader.LoadedPartsList.Select(p => p.name));
            modCtrlStructure.AllowedResources.AddRange(PartResourceLibrary.Instance.resourceDefinitions.Cast<PartResourceDefinition>().Select(r => r.name));

            foreach (var modFile in GetModFiles())
            {
                modCtrlStructure.OptionalPlugins.Add(new DllFile
                {
                    FilePath = GetRelativePath(modFile),
                    Sha = appendSha ? Common.CalculateSha256FileHash(modFile) : string.Empty,
                    Text = ModRequirements.Describe(Path.GetFileNameWithoutExtension(modFile), GetVersion(modFile))
                });
            }

            LunaXmlSerializer.WriteToXmlFile(modCtrlStructure, CommonUtil.CombinePaths(MainSystem.KspPath, "LMPModControl.xml"));
            LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.ModFileGenerated, 5f, ScreenMessageStyle.UPPER_CENTER);
        }

        public void CheckCommonStockParts()
        {
            var missingPartsCount = 0;
            var missingResourcesCount = 0;
            var modFile = new ModControlStructure();
            modFile.SetDefaultAllowedParts();
            modFile.SetDefaultAllowedResources();

            LunaLog.Log("[LMP]: Missing parts start");
            foreach (var part in PartLoader.LoadedPartsList.Where(p => !modFile.AllowedParts.Contains(p.name)))
            {
                missingPartsCount++;
                LunaLog.Log($"[LMP]: Missing part: '{part.name}'");
            }
            LunaLog.Log("[LMP]: Missing parts end");

            LunaLog.Log("[LMP]: Missing resources start");
            foreach (var resource in PartResourceLibrary.Instance.resourceDefinitions.Cast<PartResourceDefinition>().Select(r => r.name)
                .Where(r => !modFile.AllowedResources.Contains(r)))
            {
                missingResourcesCount++;
                LunaLog.Log($"[LMP]: Missing resource: '{resource}'");
            }
            LunaLog.Log("[LMP]: Missing resources end");

            if (missingPartsCount > 0 && missingResourcesCount <= 0)
            {
                LunaScreenMsg.PostScreenMessage($"{missingPartsCount} missing part(s) from Common.dll printed to log ({PartLoader.LoadedPartsList.Count} total)",
                    5f, ScreenMessageStyle.UPPER_CENTER);
            }
            else if (missingPartsCount <= 0 && missingResourcesCount <= 0)
            {
                LunaScreenMsg.PostScreenMessage("No missing parts/resources from Common.dll", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            else if (missingPartsCount <= 0 && missingResourcesCount > 0)
            {
                LunaScreenMsg.PostScreenMessage($"{missingResourcesCount} missing resources from Common.dll printed to log ({PartResourceLibrary.Instance.resourceDefinitions.Count} total)", 5f, ScreenMessageStyle.UPPER_CENTER);
            }
            else
            {
                LunaScreenMsg.PostScreenMessage($"{missingPartsCount} missing part(s) from Common.dll printed to log ({PartLoader.LoadedPartsList.Count} total). " +
                    $"{missingResourcesCount} missing resources from Common.dll printed to log ({PartResourceLibrary.Instance.resourceDefinitions.Count} total)",
                    5f, ScreenMessageStyle.UPPER_CENTER);
            }
        }

        public IEnumerable<string> GetBannedPartsFromPartNames(IEnumerable<string> partNames)
        {
            var bannedParts = partNames.Where(p => !ModControlData.AllowedParts.Contains(p)).ToList();
            return bannedParts.Distinct();
        }

        public IEnumerable<string> GetBannedResourcesFromResourceNames(IEnumerable<string> resourceNames)
        {
            var bannedResources = resourceNames.Where(r => !ModControlData.AllowedResources.Contains(r)).ToList();
            return bannedResources.Distinct();
        }

        public List<string> GetInstalledExpansions()
        {
            var expansionsInfo = ExpansionsInfo?.GetValue(ExpansionsLoader.Instance);
            if (expansionsInfo != null)
            {
                var type = expansionsInfo.GetType();
                if (type.GetProperty("Keys")?.GetValue(expansionsInfo, null) is ICollection<string> keys)
                {
                    return keys.ToList();
                }
            }

            return null;
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Return the *.dll files that you have in the GameData folder and it's subdirectories except the ones from LMP and Squad
        /// </summary>
        /// <returns></returns>
        private static IEnumerable<string> GetModFiles()
        {
            var gameDataDir = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData");

            foreach (var file in Directory.GetFiles(gameDataDir, "*.dll"))
            {
                yield return file;
            }

            foreach (var modDirectory in Directory.GetDirectories(gameDataDir))
            {
                var relPathFolder = modDirectory.Substring(modDirectory.ToLower().IndexOf("gamedata", StringComparison.Ordinal) + 9).Replace("\\", "/");
                if (relPathFolder.StartsWith("squad", StringComparison.OrdinalIgnoreCase) || relPathFolder.StartsWith("lunamultiplayer", StringComparison.OrdinalIgnoreCase))
                    continue;

                var filesInModFolder = Directory.GetFiles(modDirectory, "*.dll", SearchOption.AllDirectories);
                foreach (var file in filesInModFolder)
                {
                    yield return file;
                }
            }
        }

        private static string GetRelativePath(string file) => GetPathInGameData(file).ToLowerInvariant();

        private static string GetPathInGameData(string file)
        {
            return file.Substring(file.ToLowerInvariant().IndexOf("gamedata", StringComparison.Ordinal) + 9).Replace('\\', '/');
        }

        #endregion
    }
}
