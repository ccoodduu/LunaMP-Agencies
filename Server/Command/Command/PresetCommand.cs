using Server.Agency;
using Server.Command.Command.Base;
using Server.Log;
using Server.Settings;
using Server.Settings.Structures;
using System;
using System.Linq;

namespace Server.Command.Command
{
    public class PresetCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var name = commandArgs?.Trim();
            if (!ServerPresets.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                LunaLog.Normal("Usage: /preset <name>");
                foreach (var preset in ServerPresets.Names) LunaLog.Normal($"  {preset}: {ServerPresets.Summary(preset)}");
                return string.IsNullOrEmpty(name);
            }

            if (ServerPresets.Apply(name) > 0) LunaLog.Normal("Restart the server to play with these settings.");
            ShowWhoStaysOutside(new GeneralSettings().Read().AgencyForNewPlayers);
            return true;
        }

        private static void ShowWhoStaysOutside(string commonAgency)
        {
            if (string.IsNullOrEmpty(commonAgency)) return;
            var outside = AgencyStore.Agencies.Values.Where(a => !string.Equals(a.Name, commonAgency, StringComparison.OrdinalIgnoreCase))
                .SelectMany(a => a.Members.Select(m => (m.DisplayName, m.UniqueId, Agency: a.Name))).ToArray();
            if (outside.Length == 0) return;

            LunaLog.Normal($"Players who already have an agency keep it. To move them into '{commonAgency}', type this after the restart:");
            foreach (var player in outside) LunaLog.Normal($"  {player.DisplayName}, in '{player.Agency}': /moveplayeragency {player.UniqueId} {commonAgency}");
        }
    }
}
