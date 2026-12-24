using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpCommon.Dlc
{
    /// <summary>
    /// KSP names a DLC by its folder in GameData/SquadExpansion. Breaking Ground is called "Serenity" there.
    /// </summary>
    public static class DlcRules
    {
        private const string Root = "SquadExpansion/";

        public static KspDlc FromFolder(string folder)
        {
            switch (folder)
            {
                case "MakingHistory": return KspDlc.MakingHistory;
                case "Serenity": return KspDlc.BreakingGround;
                default: return KspDlc.None;
            }
        }

        public static KspDlc FromFolders(IEnumerable<string> folders) =>
            (folders ?? Enumerable.Empty<string>()).Aggregate(KspDlc.None, (dlcs, folder) => dlcs | FromFolder(folder));

        /// <param name="partUrl">For example "SquadExpansion/Serenity/Parts/Robotics/hinge_01/hinge_01"</param>
        public static KspDlc OfPart(string partUrl) => partUrl != null && partUrl.StartsWith(Root, StringComparison.Ordinal)
            ? FromFolder(partUrl.Substring(Root.Length).Split('/')[0])
            : KspDlc.None;

        /// <param name="and">In the language of the player</param>
        public static string Titles(KspDlc dlcs, string and = "and") => string.Join($" {and} ", new[]
        {
            (dlcs & KspDlc.MakingHistory) != 0 ? "Making History" : null,
            (dlcs & KspDlc.BreakingGround) != 0 ? "Breaking Ground" : null
        }.Where(title => title != null).ToArray());
    }
}
