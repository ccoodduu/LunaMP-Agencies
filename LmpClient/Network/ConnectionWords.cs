using LmpClient.Localization;
using LmpClient.Localization.Structures;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Connection;

namespace LmpClient.Network
{
    /// <summary>
    /// What the player reads about the connection: what is wrong, and what helps
    /// </summary>
    public static class ConnectionWords
    {
        private const int Steps = 9;

        private static ConnectionText Text => LocalizationContainer.ConnectionText;

        /// <summary>
        /// Why the last connection ended
        /// </summary>
        public static ConnectionProblem Problem { get; private set; }

        /// <summary>The window to connect shows it, and in a flight a message</summary>
        public static void Ended(string reason) => MainSystem.Singleton.Status = Explain(reason);

        public static void Joins(int step) => MainSystem.Singleton.Status = string.Format(Text.Joining, step, Steps);

        private static string Explain(string reason)
        {
            Problem = ConnectionProblems.Find(reason, out var detail);
            var name = SettingsSystem.CurrentSettings.PlayerName;
            switch (Problem)
            {
                case ConnectionProblem.None: return string.Empty;
                case ConnectionProblem.NoAnswer: return Text.NoAnswer;
                case ConnectionProblem.NoSuchAddress: return Text.NoSuchAddress;
                case ConnectionProblem.WrongPassword: return Text.WrongPassword;
                case ConnectionProblem.ServerFull: return Text.ServerFull;
                case ConnectionProblem.NameTaken: return string.Format(Text.NameTaken, name);
                case ConnectionProblem.NameNotAllowed: return string.Format(Text.NameNotAllowed, name);
                case ConnectionProblem.NameReserved: return string.Format(Text.NameReserved, name);
                case ConnectionProblem.NameTooLong: return string.Format(Text.NameTooLong, name, detail);
                case ConnectionProblem.StillConnected: return Text.StillConnected;
                case ConnectionProblem.Banned: return detail == "" ? Text.Banned : string.Format(Text.BannedBecause, detail);
                case ConnectionProblem.Kicked: return detail == "" ? Text.Kicked : string.Format(Text.KickedBecause, detail);
                case ConnectionProblem.OtherVersion: return Text.OtherVersion;
                case ConnectionProblem.ConnectionLost: return Text.ConnectionLost;
                case ConnectionProblem.ServerStopped: return Text.ServerStopped;
                case ConnectionProblem.ServerRestarts: return Text.ServerRestarts;
                case ConnectionProblem.OtherMods: return Text.OtherMods;
                case ConnectionProblem.AgencyJoined: return string.Format(Text.AgencyJoined, detail);
                case ConnectionProblem.MovedToAgency: return string.Format(Text.MovedToAgency, detail);
                case ConnectionProblem.AgencyLeft: return string.Format(Text.AgencyLeft, detail);
                case ConnectionProblem.AgencyKickedYou: return string.Format(Text.AgencyKickedYou, detail);
                case ConnectionProblem.AgencyDissolved: return string.Format(Text.AgencyDissolved, detail);
                default: return WithoutPrefix(reason);
            }
        }

        private static string WithoutPrefix(string reason) =>
            reason.StartsWith(ConnectionProblems.Handshake) ? reason.Substring(ConnectionProblems.Handshake.Length) : reason;
    }
}
