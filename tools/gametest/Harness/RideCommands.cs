using System;
using System.Collections.Generic;
using System.Linq;
using LmpClient.Systems.Aboard;
using LmpClient.Systems.SettingsSys;

namespace LmpTestHarness
{
    /// <summary>
    /// Going aboard the vessel of a friend, with the buttons of the status window.
    /// </summary>
    internal static class RideCommands
    {
        private static readonly string[] Dialogs = { "LmpInvitation", "LmpLeaveCraft", "LmpWantsAboard" };

        /// <summary>
        /// join &lt;player&gt;, cancel, leave, invite, askme &lt;true or false&gt; (the option), press &lt;button of a question&gt;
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
                case "askme": SettingsSystem.CurrentSettings.AskBeforeBoarding = bool.Parse(args[1]); break;
                case "press":
                    var question = Questions().First();
                    question.dialogToDisplay.Options.OfType<DialogGUIButton>().First(b => b.OptionText == args[1]).OptionSelected();
                    if (question) question.Dismiss();
                    break;
                default: throw new ArgumentException(args[0]);
            }

            return State();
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
