using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.Hosting;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Agency;
using LmpCommon.Enums;
using UnityEngine;

namespace LmpClient.Windows.Hosting
{
    /// <summary>
    /// The part of the connection window that starts a server on this computer.
    /// </summary>
    internal static class HostDrawer
    {
        private static readonly string[] Presets = { "sharedbase", "bases", "rivals" };

        private static bool _open;
        private static int _preset;
        private static string _password = "";

        private static HostSystem System => HostSystem.Singleton;
        private static HostText Text => LocalizationContainer.HostText;

        /// <summary>
        /// Answers whether it is open, and there is no room for a long list below it.
        /// </summary>
        public static bool Draw()
        {
            if (!HostSystem.Available || System.Folder == null) return false;

            _open = GUILayout.Toggle(_open, Text.Host, GUI.skin.button);
            if (!_open && System.State == HostState.NoServer && System.Failure.Count == 0) return false;

            switch (System.State)
            {
                case HostState.NoServer:
                    DrawFailure();
                    if (System.IsUpdating) GUILayout.Label(Text.Updating);
                    else if (!System.HasProgram) DrawNoProgram();
                    else if (System.ServerBuild != AgenciesBuild.Number) DrawOtherBuild();
                    else DrawStart();
                    if (!System.HasProgram || System.IsChosenFolder) DrawFolder();
                    break;
                case HostState.Starting:
                    GUILayout.Label(Text.Starting);
                    if (System.CanStop && GUILayout.Button(Text.Stop)) System.Stop();
                    break;
                case HostState.Running:
                    DrawRunning();
                    break;
                case HostState.Stopping:
                    GUILayout.Label(Text.Stopping);
                    break;
            }

            if (System.TakesLong) GUILayout.Label(Text.TakesLong);
            return _open;
        }

        private static void DrawFolder()
        {
            GUILayout.Label(Text.OtherFolder);
            var folder = TextInput.Field(SettingsSystem.CurrentSettings.ServerFolder);
            if (folder == SettingsSystem.CurrentSettings.ServerFolder) return;
            SettingsSystem.CurrentSettings.ServerFolder = folder;
            SettingsSystem.SaveSettings();
        }

        private static void DrawNoProgram()
        {
            if (GUILayout.Button(Text.Download)) System.UpdateServer();
            GUILayout.Label(string.Format(Text.NoProgram, System.Folder.ProgramPath));
        }

        private static void DrawOtherBuild()
        {
            if (System.ServerBuild > AgenciesBuild.Number) GUILayout.Label(string.Format(Text.NewerServer, System.Folder.Location));
            else
            {
                GUILayout.Label(string.Format(Text.OlderServer, System.Folder.Location));
                if (GUILayout.Button(Text.Update)) System.UpdateServer();
            }
        }

        private static void DrawStart()
        {
            if (System.IsNew)
            {
                GUILayout.Label(Text.NewGame);
                _preset = GUILayout.Toolbar(_preset, new[] { Text.SharedBase, Text.Bases, Text.Rivals });
                GUILayout.Label(new[] { Text.SharedBaseMeans, Text.BasesMeans, Text.RivalsMeans }[_preset]);
                GUILayout.BeginHorizontal();
                GUILayout.Label(Text.Password);
                _password = TextInput.Password(_password, GUILayout.Width(150));
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label(string.Format(Text.GoesOn, System.Folder.Location));
            }

            if (GUILayout.Button(Text.Start)) System.Start(Presets[_preset], _password.Trim());
        }

        private static void DrawRunning()
        {
            GUILayout.Label(System.CanStop ? string.Format(Text.Running, System.Server.Port) : string.Format(Text.RunsByItself, System.Folder.Location));
            GUILayout.BeginHorizontal();
            if (MainSystem.NetworkState <= ClientState.Disconnected && GUILayout.Button(Text.Join)) System.Join();
            if (System.CanStop && GUILayout.Button(Text.Stop)) System.Stop();
            GUILayout.EndHorizontal();
        }

        private static void DrawFailure()
        {
            foreach (var line in System.Failure) GUILayout.Label(line);
        }
    }
}
