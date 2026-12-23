using Server.Client;
using Server.Command.Command.Base;
using Server.Log;
using Server.System;
using System;
using System.Linq;

namespace Server.Command.Command
{
    public class RequireModsCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var words = (commandArgs ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var mods = words.Skip(1).ToArray();
            if (words.Length == 0 || !mods.All(IsMod))
            {
                LunaLog.Normal("Usage: /requiremods <player> [+mod] [-mod]");
                LunaLog.Normal("  Everybody who joins from then on needs the mods of this player that change parts. Graphics stay optional.");
                LunaLog.Normal("  A mod is named like its folder in GameData: with + everybody needs it, with - nobody does.");
                return words.Length == 0;
            }

            var client = ClientRetriever.GetClientByName(words[0]);
            if (client == null)
            {
                LunaLog.Error($"{words[0]} is not connected");
                return false;
            }

            ModFileSystem.AskForMods(client, Names(mods, '+'), Names(mods, '-'));
            LunaLog.Normal($"Asked {client.PlayerName} for the mods");
            return true;
        }

        private static bool IsMod(string word) => word.Length > 1 && (word[0] == '+' || word[0] == '-');

        private static string[] Names(string[] mods, char sign) => mods.Where(mod => mod[0] == sign).Select(mod => mod.Substring(1)).ToArray();
    }
}
