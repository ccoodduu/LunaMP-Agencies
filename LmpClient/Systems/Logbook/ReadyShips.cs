using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Agency;
using LmpClient.Systems.KscWalk;
using LmpClient.Systems.Quicksave;
using LmpClient.Utilities;
using LmpCommon;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.Logbook
{
    /// <summary>
    /// The craft that we made for the first missions (tools/craft). Nothing gets into the saved game before a player saves or launches one.
    /// </summary>
    public static class ReadyShips
    {
        private const float SecondsBetweenLooks = 3;

        private static string _ship;
        private static string _missing;
        private static float _lookedAt;

        private static FirstMissionText Text => LocalizationContainer.FirstMissionText;

        /// <summary>
        /// Not from a flight, which the player would leave for it
        /// </summary>
        public static bool CanTake => !HighLogic.LoadedSceneIsFlight;

        public static void Take(string ship)
        {
            var craft = Load(ship);
            if (craft == null)
            {
                LunaScreenMsg.PostScreenMessage(string.Format(Text.NoShip, ship), 10f, ScreenMessageStyle.UPPER_CENTER);
                return;
            }

            craft.SetValue("description", Text.About(ship), true);
            var path = Path.Combine(Application.temporaryCachePath, $"{ship}.craft");
            craft.Save(path);
            Homecoming.SaveUnfinishedCraft();
            LunaLog.Log($"[LMP]: Takes the ready ship {ship}");
            if (HighLogic.LoadedSceneIsEditor && EditorDriver.editorFacility == EditorFacility.VAB)
            {
                EditorLogic.LoadShipFromFile(path);
                return;
            }

            KscBuildingScreens.Close(KscBuildingSystem.Singleton.Current);
            TradeClient.EnterEditor(path, "VAB");
        }

        /// <summary>
        /// Everything that keeps this agency from launching the ship now, as a sentence, or null
        /// </summary>
        public static string Missing(string ship)
        {
            if (ship == _ship && Time.realtimeSinceStartup < _lookedAt + SecondsBetweenLooks) return _missing;
            _ship = ship;
            _lookedAt = Time.realtimeSinceStartup;
            var missing = Load(ship) is ConfigNode craft ? FindMissing(ship, craft).ToArray() : new string[0];
            return _missing = missing.Length == 0 ? null : string.Format(Text.Missing, string.Join("; ", missing));
        }

        public static IEnumerable<string> Technologies(string ship) => Load(ship) is ConfigNode craft ? Parts(craft).Select(p => p.TechRequired).Distinct() : new string[0];

        // KSP writes the name with a number behind it.
        private static IEnumerable<AvailablePart> Parts(ConfigNode craft) => craft.GetNodes("PART").Select(n => n.GetValue("part"))
            .Select(name => PartLoader.getPartInfoByName(name.Substring(0, name.LastIndexOf('_')))).Where(p => p != null);

        private static ConfigNode Load(string ship) => ConfigNode.Load(CommonUtil.CombinePaths(MainSystem.KspPath, "GameData", "LunaMultiplayer", "ReadyShips", $"{ship}.craft"));

        private static IEnumerable<string> FindMissing(string ship, ConfigNode craft)
        {
            var nodes = craft.GetNodes("PART");
            var parts = Parts(craft).ToArray();

            var technologies = parts.Where(p => !ResearchAndDevelopment.PartTechAvailable(p)).Select(p => p.TechRequired).Distinct().Select(ResearchAndDevelopment.GetTechnologyTitle).ToArray();
            if (technologies.Length > 0) yield return string.Format(Text.MissingTechnologies, string.Join(", ", technologies), FirstScience.Missing(ship).ToString("0.#"));
            var unpaid = parts.Where(p => ResearchAndDevelopment.PartTechAvailable(p) && !ResearchAndDevelopment.PartModelPurchased(p)).Select(p => p.title).Distinct().ToArray();
            if (unpaid.Length > 0) yield return string.Format(Text.MissingParts, string.Join(", ", unpaid));

            var tons = parts.Sum(p => p.partPrefab.mass + p.partPrefab.Resources.Sum(r => r.amount * r.info.density));
            if (tons > GameVariables.Instance.GetCraftMassLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.LaunchPad), true))
                yield return string.Format(Text.MissingPad, tons.ToString("0"));
            if (nodes.Length > GameVariables.Instance.GetPartCountLimit(ScenarioUpgradeableFacilities.GetFacilityLevel(SpaceCenterFacility.VehicleAssemblyBuilding), true))
                yield return string.Format(Text.MissingVab, nodes.Length);

            var cost = parts.Sum(p => p.cost);
            if (Funding.Instance != null && Funding.Instance.Funds < cost) yield return string.Format(Text.MissingFunds, cost.ToString("N0"));
        }
    }
}
