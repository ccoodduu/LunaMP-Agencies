using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpCommon;
using LmpCommon.Ksc;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.Status
{
    /// <summary>
    /// The games tell each other in English what their players do. Here it is said in the language of whoever reads it.
    /// </summary>
    internal static class StateInWords
    {
        private static readonly Dictionary<string, Func<PlayerStateText, string>> Known = new Dictionary<string, Func<PlayerStateText, string>>
        {
            [StatusTexts.Syncing] = t => t.Syncing,
            [StatusTexts.InsideSafetyBubble] = t => t.SafetyBubble,
            [StatusTexts.Docked] = t => t.Docked,
            [StatusTexts.Escaping] = t => t.Escaping,
            [StatusTexts.Encountering] = t => t.Encountering,
            [StatusTexts.Flying] = t => t.Flying,
            [StatusTexts.Landed] = t => t.Landed,
            [StatusTexts.Orbiting] = t => t.Orbiting,
            [StatusTexts.Launching] = t => t.Launching,
            [StatusTexts.Splashed] = t => t.Splashed,
            [StatusTexts.Ascending] = t => t.Ascending,
            [StatusTexts.Descending] = t => t.Descending,
            [StatusTexts.WaitingControl] = t => t.WaitingControl,
            [StatusTexts.Spectating] = t => t.Spectating,
            [StatusTexts.BuildingVab] = t => t.BuildingVab,
            [StatusTexts.BuildingSph] = t => t.BuildingSph,
            [StatusTexts.SpaceCenter] = t => t.SpaceCenter,
            [StatusTexts.TrackStation] = t => t.TrackingStation,
            [StatusTexts.MissionControl] = t => t.MissionControl,
            [StatusTexts.AstronautComplex] = t => t.AstronautComplex,
            [StatusTexts.Administration] = t => t.Administration,
            [StatusTexts.Research] = t => t.Research,
        };

        private static readonly Dictionary<string, string> Said = new Dictionary<string, string>();
        private static PlayerStateText _language;

        public static string Of(PlayerStatus player)
        {
            // Nobody is inside a launch pad. It only says where the next flight of the player begins.
            if (player.Building != KscBuilding.None && player.Building != KscBuilding.LaunchPad && player.Building != KscBuilding.Runway)
            {
                var inside = LocalizationContainer.BuildingsText.In(player.Building);
                return char.ToLower(inside[0]) + inside.Substring(1);
            }

            if (string.IsNullOrEmpty(player.StatusText)) return string.Empty;

            if (_language != LocalizationContainer.PlayerStateText || Said.Count > 200)
            {
                _language = LocalizationContainer.PlayerStateText;
                Said.Clear();
            }

            if (!Said.TryGetValue(player.StatusText, out var words)) Said[player.StatusText] = words = Translate(player.StatusText);
            return string.IsNullOrEmpty(player.VesselText) ? words : $"{words} ({player.VesselText})";
        }

        private static string Translate(string state)
        {
            var known = Known.FirstOrDefault(k => state == k.Key || state.StartsWith(k.Key + " ", StringComparison.Ordinal));
            return known.Key == null ? state : string.Format(known.Value(_language), state.Substring(known.Key.Length).Trim());
        }
    }
}
