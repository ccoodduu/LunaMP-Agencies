using System;
using System.Text.RegularExpressions;

namespace LmpCommon.Connection
{
    /// <summary>
    /// The server, the network library and the client give a reason in English for the end of a connection. This recognizes it, so that the
    /// player reads in plain words and in the own language what to do.
    /// </summary>
    public static class ConnectionProblems
    {
        public const string Quit = "Quit", QuitToMenu = "Quit to main menu", Cancelled = "Cancelled connection to server";
        public const string NoSuchAddress = "Hostname resolution failed", NoAnswer = "Initial connection timeout";
        public const string WrongPassword = "Invalid password", ServerFull = "Server full", NameTaken = "Username already taken", Banned = "Banned";
        public const string ReservedName = "Using reserved name", NameTooLong = "Username too long. Max chars: ", NameTooShort = "Username too short. Min chars: 1";
        public const string NameCharacters = "Invalid username characters (only A-Z, a-z, numbers, - and _)";
        public const string StillConnected = "You are still connected from before. Try again in a few seconds";
        public const string Kicked = "Kicked from the server: ", KickedAndBanned = "You were banned from the server: ";
        public const string OtherVersion = "Version mismatch: ", OtherBuild = "Agencies build mismatch: ";
        public const string ServerStopped = "Server is shutting down", ServerCrashed = "Fatal error server side", ServerRestarts = "Server is restarting";
        public const string OtherMods = "The host changed which mods everybody needs. Join again, and you read if something is missing";
        /// <summary>{0} is the agency</summary>
        public const string AgencyCreated = "Created agency '{0}'. Reconnecting to load its career state.", AgencyJoined = "You joined '{0}'. Reconnecting to load its career state.";
        public const string AgencyLeft = "You left '{0}'. Reconnecting to your solo agency.", AgencyKickedYou = "You were kicked from '{0}'. Reconnecting to your solo agency.";
        public const string AgencyDissolved = "'{0}' was dissolved. Reconnecting to your own agency.", MovedToAgency = "An admin moved you to '{0}'. Reconnecting to load its career state.";
        /// <summary>Of Lidgren</summary>
        public const string NoResponse = "Failed to establish connection - no response from remote host", TimedOut = "Connection timed out";

        /// <summary>What the client writes before the answer of the server to a handshake</summary>
        public const string Handshake = "Handshake failure: ";

        private static readonly Tuple<string, ConnectionProblem>[] Known =
        {
            Tuple.Create(QuitToMenu, ConnectionProblem.None),
            Tuple.Create(Quit, ConnectionProblem.None),
            Tuple.Create(Cancelled, ConnectionProblem.None),
            Tuple.Create(NoAnswer, ConnectionProblem.NoAnswer),
            Tuple.Create(NoResponse, ConnectionProblem.NoAnswer),
            Tuple.Create(NoSuchAddress, ConnectionProblem.NoSuchAddress),
            Tuple.Create(WrongPassword, ConnectionProblem.WrongPassword),
            Tuple.Create(ServerFull, ConnectionProblem.ServerFull),
            Tuple.Create(NameTaken, ConnectionProblem.NameTaken),
            Tuple.Create(StillConnected, ConnectionProblem.StillConnected),
            Tuple.Create(ReservedName, ConnectionProblem.NameReserved),
            Tuple.Create(NameTooShort, ConnectionProblem.NameNotAllowed),
            Tuple.Create(NameCharacters, ConnectionProblem.NameNotAllowed),
            Tuple.Create(NameTooLong, ConnectionProblem.NameTooLong),
            Tuple.Create(Banned, ConnectionProblem.Banned),
            Tuple.Create(KickedAndBanned, ConnectionProblem.Banned),
            Tuple.Create(Kicked, ConnectionProblem.Kicked),
            Tuple.Create(OtherVersion, ConnectionProblem.OtherVersion),
            Tuple.Create(TimedOut, ConnectionProblem.ConnectionLost),
            Tuple.Create(OtherBuild, ConnectionProblem.OtherVersion),
            Tuple.Create(ServerStopped, ConnectionProblem.ServerStopped),
            Tuple.Create(ServerCrashed, ConnectionProblem.ServerStopped),
            Tuple.Create(ServerRestarts, ConnectionProblem.ServerRestarts),
            Tuple.Create(OtherMods, ConnectionProblem.OtherMods),
            Tuple.Create(AgencyCreated, ConnectionProblem.AgencyJoined),
            Tuple.Create(AgencyJoined, ConnectionProblem.AgencyJoined),
            Tuple.Create(MovedToAgency, ConnectionProblem.MovedToAgency),
            Tuple.Create(AgencyLeft, ConnectionProblem.AgencyLeft),
            Tuple.Create(AgencyKickedYou, ConnectionProblem.AgencyKickedYou),
            Tuple.Create(AgencyDissolved, ConnectionProblem.AgencyDissolved),
        };

        /// <param name="reason">In English</param>
        /// <param name="detail">What is not in the known part, for example why the host kicked somebody, how long a name may be or which agency it is</param>
        public static ConnectionProblem Find(string reason, out string detail)
        {
            detail = string.Empty;
            if (string.IsNullOrEmpty(reason)) return ConnectionProblem.Other;
            if (reason.StartsWith(Handshake, StringComparison.Ordinal)) reason = reason.Substring(Handshake.Length);

            foreach (var known in Known)
                if (Matches(reason, known.Item1, out detail))
                    return known.Item2;
            return ConnectionProblem.Other;
        }

        private static bool Matches(string reason, string known, out string detail)
        {
            detail = string.Empty;
            var parts = (known.EndsWith(": ", StringComparison.Ordinal) ? known + "{0}" : known).Split(new[] { "{0}" }, StringSplitOptions.None);
            if (parts.Length == 1) return reason == known;
            if (reason.Length < parts[0].Length + parts[1].Length || !reason.StartsWith(parts[0], StringComparison.Ordinal) || !reason.EndsWith(parts[1], StringComparison.Ordinal)) return false;
            detail = reason.Substring(parts[0].Length, reason.Length - parts[0].Length - parts[1].Length).Trim();
            return true;
        }

        /// <summary>
        /// Whether every server takes this name. How long it may be is a setting of the server.
        /// </summary>
        public static bool IsNameAllowed(string name) => name != null && Regex.IsMatch(name, "^[-_a-zA-Z0-9]+$");
    }
}
