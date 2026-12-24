using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.AgenciesUpdate;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using UnityEngine;

namespace LmpClient.Windows.Update
{
    public partial class UpdateWindow
    {
        private static UpdateWindowText Text => LocalizationContainer.UpdateWindowText;

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);

            var info = Info;
            if (info != null)
            {
                GUILayout.Label(string.Format(Text.Current, AgenciesBuild.Number));
                GUILayout.Label(string.Format(Text.Latest, info.Build), BoldGreenLabelStyle);

                if (!string.IsNullOrEmpty(Failure))
                    GUILayout.Label(Failure, BoldRedLabelStyle);

                GUILayout.Label(Text.Changelog);
                _scrollPos = GUILayout.BeginScrollView(_scrollPos, GUILayout.Width(WindowWidth - 5), GUILayout.Height(WindowHeight - 190));
                GUILayout.Label(info.Changelog ?? string.Empty);
                GUILayout.EndScrollView();

                var settings = SettingsSystem.CurrentSettings;
                if (AgenciesUpdateClient.CanInstall) DrawInstallOptions(settings);

                GUILayout.BeginHorizontal();
                if (!AgenciesUpdateClient.CanInstall)
                {
                    if (GUILayout.Button(Text.OpenPage))
                        Application.OpenURL(AgenciesBuild.ReleasesPage);
                }
                else if (!string.IsNullOrEmpty(Failure))
                {
                    if (GUILayout.Button(Text.Retry))
                        AgenciesUpdateClient.Retry(info);
                }
                else if (GUILayout.Button(Text.UpdateOnExit))
                    AgenciesUpdateClient.StartDownload(info);

                if (GUILayout.Button(Text.Skip))
                {
                    settings.AgenciesSkippedBuild = info.Build;
                    SettingsSystem.SaveSettings();
                    Display = false;
                }
                if (GUILayout.Button(Text.Later))
                    Display = false;
                GUILayout.EndHorizontal();
            }
            else if (GUILayout.Button(Text.Close))
                Display = false;

            GUILayout.Label(string.Format(Text.Status, Status));

            GUILayout.EndVertical();
        }

        private static void DrawInstallOptions(SettingStructure settings)
        {
            var auto = GUILayout.Toggle(settings.AgenciesAutoUpdate, Text.AlwaysUpdate);
            var relaunch = GUILayout.Toggle(settings.AgenciesRelaunchAfterUpdate, Text.Relaunch);
            if (auto == settings.AgenciesAutoUpdate && relaunch == settings.AgenciesRelaunchAfterUpdate) return;

            settings.AgenciesAutoUpdate = auto;
            settings.AgenciesRelaunchAfterUpdate = relaunch;
            SettingsSystem.SaveSettings();
        }
    }
}
