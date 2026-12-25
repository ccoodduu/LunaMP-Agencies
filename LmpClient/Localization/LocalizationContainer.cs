using LmpClient.Localization.Structures;
using LmpClient.Utilities;
using LmpCommon.Xml;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LmpClient.Localization
{
    public static class LocalizationContainer
    {
        public static readonly List<string> Languages = new List<string>();
        public static string CurrentLanguage { get; set; } = "English";

        public static AdminWindowText AdminWindowText = new AdminWindowText();
        public static BannedPartsResourcesWindowText BannedPartsResourcesWindowText = new BannedPartsResourcesWindowText();
        public static ChatWindowText ChatWindowText = new ChatWindowText();
        public static ConnectionWindowText ConnectionWindowText = new ConnectionWindowText();
        public static CraftLibraryWindowText CraftLibraryWindowText = new CraftLibraryWindowText();
        public static ModWindowText ModWindowText = new ModWindowText();
        public static OptionsWindowText OptionsWindowText = new OptionsWindowText();
        public static ServerListWindowText ServerListWindowText = new ServerListWindowText();
        public static StatusWindowText StatusWindowText = new StatusWindowText();
        public static DisclaimerDialogText DisclaimerDialogText = new DisclaimerDialogText();
        public static InstallDialogText InstallDialogText = new InstallDialogText();
        public static ScreenshotWindowText ScreenshotWindowText = new ScreenshotWindowText();
        public static ScreenText ScreenText = new ScreenText();
        public static ButtonTooltips ButtonTooltips = new ButtonTooltips();
        public static UpdateWindowText UpdateWindowText = new UpdateWindowText();
        public static CompatibleDialogText CompatibleDialogText = new CompatibleDialogText();
        public static ServerListFiltersText ServerListFiltersText = new ServerListFiltersText();
        public static LogbookWindowText LogbookWindowText = new LogbookWindowText();
        public static SteamText SteamText = new SteamText();
        public static HostText HostText = new HostText();
        public static VoiceText VoiceText = new VoiceText();
        public static ReportText ReportText = new ReportText();
        public static TradeText TradeText = new TradeText();
        public static ToolingText ToolingText = new ToolingText();
        public static AgencyMessageText AgencyMessageText = new AgencyMessageText();
        public static AgencyWindowText AgencyWindowText = new AgencyWindowText();
        public static SharedEditorText SharedEditorText = new SharedEditorText();
        public static GoBackText GoBackText = new GoBackText();
        public static WarpTogetherText WarpTogetherText = new WarpTogetherText();
        public static AboardText AboardText = new AboardText();
        public static FlyAlongText FlyAlongText = new FlyAlongText();
        public static FirstMissionText FirstMissionText = new FirstMissionText();
        public static MissionControlWindowText MissionControlWindowText = new MissionControlWindowText();
        public static MarkersWindowText MarkersWindowText = new MarkersWindowText();
        public static BuildingsText BuildingsText = new BuildingsText();
        public static WelcomeText WelcomeText = new WelcomeText();
        public static PlayerStateText PlayerStateText = new PlayerStateText();
        public static ConnectionText ConnectionText = new ConnectionText();

        private static readonly string LocalizationFolder = CommonUtil.CombinePaths(MainSystem.KspPath, "GameData", "LunaMultiplayer", "Localization");

        public static string GetCurrentLanguageAsText()
        {
            return CurrentLanguage.Replace("_", " ");
        }

        #region Loading

        public static void LoadLanguages()
        {
            Languages.Clear();
            Languages.AddRange(Directory.GetDirectories(LocalizationFolder).Select(d => new DirectoryInfo(d).Name));
        }

        public static string GetNextLanguage()
        {
            for (var i = 0; i < Languages.Count; i++)
            {
                if (CurrentLanguage == Languages[i])
                {
                    return i + 1 == Languages.Count ? Languages[0] : Languages[i + 1];
                }
            }

            return Languages[0];
        }

        public static void LoadLanguage(string language)
        {
            CurrentLanguage = language;

            if (!Directory.Exists(LocalizationFolder))
            {
                Directory.CreateDirectory(LocalizationFolder);
            }

            if (!Directory.Exists(CommonUtil.CombinePaths(LocalizationFolder, language)))
            {
                Directory.CreateDirectory(CommonUtil.CombinePaths(LocalizationFolder, language));
            }

            LoadWindowTexts(language, ref AdminWindowText);
            LoadWindowTexts(language, ref BannedPartsResourcesWindowText);
            LoadWindowTexts(language, ref ChatWindowText);
            LoadWindowTexts(language, ref ConnectionWindowText);
            LoadWindowTexts(language, ref CraftLibraryWindowText);
            LoadWindowTexts(language, ref ModWindowText);
            LoadWindowTexts(language, ref OptionsWindowText);
            LoadWindowTexts(language, ref ServerListWindowText);
            LoadWindowTexts(language, ref StatusWindowText);
            LoadWindowTexts(language, ref DisclaimerDialogText);
            LoadWindowTexts(language, ref InstallDialogText);
            LoadWindowTexts(language, ref ScreenshotWindowText);
            LoadWindowTexts(language, ref ScreenText);
            LoadWindowTexts(language, ref ButtonTooltips);
            LoadWindowTexts(language, ref UpdateWindowText);
            LoadWindowTexts(language, ref CompatibleDialogText);
            LoadWindowTexts(language, ref ServerListFiltersText);
            LoadWindowTexts(language, ref LogbookWindowText);
            LoadWindowTexts(language, ref SteamText);
            LoadWindowTexts(language, ref HostText);
            LoadWindowTexts(language, ref VoiceText);
            LoadWindowTexts(language, ref ReportText);
            LoadWindowTexts(language, ref TradeText);
            LoadWindowTexts(language, ref ToolingText);
            LoadWindowTexts(language, ref AgencyMessageText);
            LoadWindowTexts(language, ref AgencyWindowText);
            LoadWindowTexts(language, ref SharedEditorText);
            LoadWindowTexts(language, ref GoBackText);
            LoadWindowTexts(language, ref WarpTogetherText);
            LoadWindowTexts(language, ref AboardText);
            LoadWindowTexts(language, ref FlyAlongText);
            LoadWindowTexts(language, ref FirstMissionText);
            LoadWindowTexts(language, ref MissionControlWindowText);
            LoadWindowTexts(language, ref MarkersWindowText);
            LoadWindowTexts(language, ref BuildingsText);
            LoadWindowTexts(language, ref WelcomeText);
            LoadWindowTexts(language, ref PlayerStateText);
            LoadWindowTexts(language, ref ConnectionText);
        }

        /// <summary>
        /// Regenerates all the translation xml files. 
        /// Usefull when you add a new string to a new text class as you don't need to edit all the xml files in every language
        /// </summary>
        public static void RegenerateTranslations()
        {
            var currentLanguage = CurrentLanguage.Clone() as string;

            foreach (var language in Languages)
            {
                LoadLanguage(language);

                LunaXmlSerializer.WriteToXmlFile(AdminWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(AdminWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(BannedPartsResourcesWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(BannedPartsResourcesWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ChatWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ChatWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ConnectionWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ConnectionWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(CraftLibraryWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(CraftLibraryWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ModWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ModWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(OptionsWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(OptionsWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ServerListWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ServerListWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(StatusWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(StatusWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(DisclaimerDialogText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(DisclaimerDialogText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(InstallDialogText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(InstallDialogText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ScreenshotWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ScreenshotWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ScreenText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ScreenText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ButtonTooltips, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ButtonTooltips)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(UpdateWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(UpdateWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(CompatibleDialogText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(CompatibleDialogText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ServerListFiltersText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ServerListFiltersText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(LogbookWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(LogbookWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(SteamText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(SteamText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(HostText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(HostText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(VoiceText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(VoiceText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ReportText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ReportText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(TradeText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(TradeText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ToolingText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ToolingText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(AgencyMessageText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(AgencyMessageText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(AgencyWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(AgencyWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(SharedEditorText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(SharedEditorText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(GoBackText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(GoBackText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(WarpTogetherText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(WarpTogetherText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(AboardText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(AboardText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(MissionControlWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(MissionControlWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(MarkersWindowText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(MarkersWindowText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(BuildingsText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(BuildingsText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(WelcomeText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(WelcomeText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(PlayerStateText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(PlayerStateText)}.xml"));
                LunaXmlSerializer.WriteToXmlFile(ConnectionText, CommonUtil.CombinePaths(LocalizationFolder, language, $"{nameof(ConnectionText)}.xml"));
            }

            LoadLanguage(currentLanguage);
        }

        #endregion

        #region Private

        /// <summary>
        /// Whatever is not translated is in English. No file is written for it, because it would keep the English of this version for ever.
        /// </summary>
        private static void LoadWindowTexts<T>(string language, ref T classToReplace) where T : class, new()
        {
            var filePath = CommonUtil.CombinePaths(LocalizationFolder, language, $"{typeof(T).Name}.xml");
            try
            {
                classToReplace = LunaXmlSerializer.ReadXmlFromPath<T>(filePath) ?? new T();
            }
            catch (Exception e)
            {
                classToReplace = new T();
                LunaLog.LogError($"Error reading '{typeof(T).Name}.xml' for language '{language}' Details: {e}");
            }
        }

        #endregion
    }
}
