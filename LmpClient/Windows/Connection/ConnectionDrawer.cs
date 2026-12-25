using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Windows.Hosting;
using LmpClient.Windows.Options;
using LmpClient.Windows.ServerList;
using LmpClient.Windows.Steam;
using LmpCommon.Connection;
using LmpCommon.Enums;
using UnityEngine;

namespace LmpClient.Windows.Connection
{
    public partial class ConnectionWindow
    {
        private static ConnectionWindowText Text => LocalizationContainer.ConnectionWindowText;
        private static SettingStructure Settings => SettingsSystem.CurrentSettings;
        private static bool IsOffline => MainSystem.NetworkState <= ClientState.Disconnected;

        protected override void DrawWindowContent(int windowId)
        {
            GUI.DragWindow(MoveRect);

            GUILayout.BeginVertical();
            DrawPlayerNameSection();
            DrawTopButtons();
            if (!string.IsNullOrEmpty(MainSystem.Singleton.Status)) GUILayout.Label(MainSystem.Singleton.Status, StatusStyle);
            var hosting = HostDrawer.Draw();
            SteamDrawer.DrawFriendsToJoin();
            if (!hosting) DrawCustomServers();
            GUILayout.EndVertical();
        }

        private void DrawCustomServers()
        {
            GUILayout.Label(Text.CustomServers);
            ScrollPos = GUILayout.BeginScrollView(ScrollPos, GUILayout.Width(WindowWidth - 5), GUILayout.Height(ListHeight));
            if (Settings.Servers.Count == 0) GUILayout.Label(Text.NoServers);

            for (var serverPos = 0; serverPos < Settings.Servers.Count; serverPos++)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Toggle(SelectedIndex == serverPos, Settings.Servers[serverPos].Name, ToggleButtonStyle)) SelectedIndex = serverPos;
                var delete = GUILayout.Button(DeleteIcon, GUILayout.Width(35));
                GUILayout.EndHorizontal();
                if (delete)
                {
                    Settings.Servers.RemoveAt(serverPos);
                    if (SelectedIndex > serverPos) SelectedIndex--;
                    SettingsSystem.SaveSettings();
                    break;
                }

                if (SelectedIndex == serverPos) DrawServerEntry(Settings.Servers[serverPos]);
            }

            GUILayout.EndScrollView();
            if (!GUILayout.Button(new GUIContent(Text.Add, PlusIcon.image))) return;
            Settings.Servers.Insert(0, new ServerEntry { Name = Text.NewServer });
            SelectedIndex = 0;
            SettingsSystem.SaveSettings();
        }

        private void DrawServerEntry(ServerEntry server)
        {
            var name = DrawField(Text.Name, server.Name);
            var address = DrawField(Text.Address, server.Address).Trim();
            var port = int.TryParse(DrawField(Text.Port, server.Port.ToString()), out var number) ? number : server.Port;
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text.Password, LabelOptions);
            var password = TextInput.Password(server.Password);
            GUILayout.EndHorizontal();
            if (name == server.Name && address == server.Address && port == server.Port && password == server.Password) return;

            server.Name = name;
            server.Address = address;
            server.Port = port;
            server.Password = password;
            SettingsSystem.SaveSettings();
        }

        private string DrawField(string label, string text)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, LabelOptions);
            text = TextInput.Field(text);
            GUILayout.EndHorizontal();
            return text;
        }

        private static void DrawTopButtons()
        {
            GUILayout.BeginHorizontal();
            if (IsOffline)
            {
                GUI.enabled = Settings.Servers.Count > SelectedIndex && SelectedIndex >= 0 && ConnectionProblems.IsNameAllowed(Settings.PlayerName);
                if (GUILayout.Button(new GUIContent(Text.Connect, ConnectBigIcon.image), IconWithTextStyle, ButtonWidth))
                {
                    var server = Settings.Servers[SelectedIndex];
                    NetworkConnection.ConnectToServer(server.Address, server.Port, server.Password);
                }
            }
            else if (GUILayout.Button(new GUIContent(Text.Cancel, DisconnectBigIcon.image), IconWithTextStyle, ButtonWidth))
            {
                NetworkConnection.Disconnect(ConnectionProblems.Cancelled);
            }

            GUI.enabled = true;
            OptionsWindow.Singleton.Display = GUILayout.Toggle(OptionsWindow.Singleton.Display, new GUIContent(Text.Settings, SettingsBigIcon.image), IconWithTextStyle, ButtonWidth);
            ServerListWindow.Singleton.Display = GUILayout.Toggle(ServerListWindow.Singleton.Display, new GUIContent(Text.Servers, ServerBigIcon.image), IconWithTextStyle, ButtonWidth);
            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// Two friends who both keep the name of a fresh installation could not play together.
        /// </summary>
        private void DrawPlayerNameSection()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(Text.PlayerName, LabelOptions);
            GUI.enabled = IsOffline;
            var newPlayerName = TextInput.Field(Settings.PlayerName, 32).Trim();
            if (newPlayerName != Settings.PlayerName)
            {
                Settings.PlayerName = newPlayerName;
                SettingsSystem.SaveSettings();
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (Settings.PlayerName == "" || Settings.PlayerName == new SettingStructure().PlayerName) GUILayout.Label(Text.ChooseName, StatusStyle);
            else if (!ConnectionProblems.IsNameAllowed(Settings.PlayerName)) GUILayout.Label(Text.WrongName, StatusStyle);
        }
    }
}
