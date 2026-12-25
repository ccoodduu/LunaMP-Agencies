using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.SettingsSys;

namespace LmpTestHarness
{
    /// <summary>
    /// Going aboard the vessel of a friend, with the buttons of the status window.
    /// </summary>
    internal static class RideCommands
    {
        private static readonly string[] Dialogs = { "LmpInvitation", "LmpLeaveCraft", "LmpWantsAboard", "LmpShipIsReady" };

        private static bool _leavesPad;
        private static int _hangsWhenLoading;
        private static bool _watchesScenes;

        /// <summary>
        /// join &lt;player&gt;, cancel, leave, invite, askme &lt;true or false&gt; (the option), press &lt;button of a question&gt;, leavepad (the vessel of this
        /// player is in orbit as soon as a friend is promised a seat), late &lt;seconds&gt; (the game hangs when it loads the next scene)
        /// </summary>
        public static object Run(string[] args)
        {
            var aboard = AboardSystem.Singleton;
            switch (args[0])
            {
                case "join": aboard.FlyAlong.Join(args[1]); break;
                case "cancel": aboard.FlyAlong.Cancel(); break;
                case "leave": aboard.FlyAlong.Leave(); break;
                case "invite": aboard.Boarding.Invite(); break;
                case "leavepad": _leavesPad = true; break;
                case "late":
                    _hangsWhenLoading = int.Parse(args[1]);
                    if (!_watchesScenes) GameEvents.onGameSceneLoadRequested.Add(new RideCommandsEvents().Hang);
                    _watchesScenes = true;
                    break;
                case "askme": SettingsSystem.CurrentSettings.AskBeforeBoarding = bool.Parse(args[1]); break;
                case "press":
                    var question = Questions().First();
                    question.dialogToDisplay.Options.OfType<DialogGUIButton>().First(b => b.OptionText.StartsWith(args[1])).OptionSelected();
                    if (question) question.Dismiss();
                    break;
                default: throw new ArgumentException(args[0]);
            }

            return State();
        }

        /// <summary>KSP's events do not take a static method.</summary>
        private class RideCommandsEvents
        {
            public void Hang(GameScenes next)
            {
                var seconds = _hangsWhenLoading;
                _hangsWhenLoading = 0;
                if (seconds > 0) System.Threading.Thread.Sleep(seconds * 1000);
            }
        }

        public static void Update()
        {
            if (!_leavesPad) return;
            var guests = ((System.Collections.IDictionary)AccessTools.Field(typeof(Boarding), "_guests").GetValue(AboardSystem.Singleton.Boarding)).Values.Cast<object>();
            if (!guests.Any(g => Traverse.Create(g).Field("IsWelcome").GetValue<bool>())) return;
            _leavesPad = false;
            VesselCommands.Orbit(new[] { "120" });
        }

        private static IEnumerable<PopupDialog> Questions() => UnityEngine.Object.FindObjectsOfType<PopupDialog>()
            .Where(d => d.dialogToDisplay != null && Dialogs.Any(name => d.dialogToDisplay.name.StartsWith(name)));

        public static object State() => new Dictionary<string, object>
        {
            ["flights"] = AboardSystem.Singleton.FlyAlong.Flights.ToDictionary(f => f.Key, f => f.Value),
            ["with"] = AboardSystem.Singleton.FlyAlong.With,
            ["canInvite"] = AboardSystem.Singleton.Boarding.CanInvite,
            ["questions"] = Questions().Select(d => d.dialogToDisplay.message).ToList(),
            ["said"] = ScreenMessages.Instance.ActiveMessages.Where(m => m.style == ScreenMessageStyle.UPPER_CENTER).Select(m => m.message).ToList(),
        };
    }
}
