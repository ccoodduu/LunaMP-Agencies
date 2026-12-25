using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Steam;
using LmpCommon.Steam;
using UnityEngine;

namespace LmpClient.Windows.Steam
{
    /// <summary>
    /// The parts of LMP's windows that are about Steam friends.
    /// </summary>
    internal static class SteamDrawer
    {
        private static string _password = "";
        private static bool _showInvitations;
        private static Vector2 _scroll;

        private static SteamSystem System => SteamSystem.Singleton;
        private static SteamText Text => LocalizationContainer.SteamText;

        public static void DrawFriendsToJoin()
        {
            GUILayout.Label(Text.Friends);
            if (System.Link == null)
            {
                GUILayout.Label(SteamSystem.WhyNoSteam);
            }
            else if (System.Joining)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(System.FriendName);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Text.Cancel, GUILayout.Width(100))) System.CancelJoin();
                GUILayout.EndHorizontal();
            }
            else
            {
                if (System.NeedsPassword) DrawPassword();
                var nobody = true;
                foreach (var friend in System.Friends)
                {
                    if (!friend.CanBeJoined) continue;
                    nobody = false;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(friend.Name);
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button(Text.Join, GUILayout.Width(100))) System.Join(friend.Id);
                    GUILayout.EndHorizontal();
                }

                if (nobody) GUILayout.Label(Text.NobodyPlays);
            }
        }

        private static void DrawPassword()
        {
            GUILayout.Label(string.Format(Text.PasswordNeeded, System.FriendName));
            GUILayout.BeginHorizontal();
            _password = TextInput.Password(_password);
            if (GUILayout.Button(Text.Join, GUILayout.Width(100)))
            {
                System.JoinAgain(_password);
                _password = "";
            }

            GUILayout.EndHorizontal();
        }

        public static void DrawInvitations()
        {
            if (System.Link == null || !System.Rules.CanInvite) return;

            _showInvitations = GUILayout.Toggle(_showInvitations, Text.InviteFriends, GUI.skin.button);
            if (!_showInvitations) return;

            _scroll = GUILayout.BeginScrollView(_scroll, GUILayout.Height(120));
            if (System.Friends.Count == 0) GUILayout.Label(Text.NobodyOnline);
            foreach (var friend in System.Friends)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(friend.Name);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(Text.Invite, GUILayout.Width(80))) System.Invite(friend);
                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();
        }

        public static void DrawSetting()
        {
            GUILayout.Label(Text.WhoMayJoin);
            var current = (int)SettingsSystem.CurrentSettings.SteamGuests;
            var chosen = GUILayout.Toolbar(current, new[] { Text.MayFriends, Text.MayInvited, Text.MayNobody });
            if (chosen != current)
            {
                SettingsSystem.CurrentSettings.SteamGuests = (SteamGuests)chosen;
                SettingsSystem.SaveSettings();
            }

            GUILayout.Label(Text.AddressWarning);
        }
    }
}
