using System;
using System.Linq;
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
        public const string OtherVersion = "Version mismatch: ", ServerStopped = "Server is shutting down";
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
            Tuple.Create(ReservedName, ConnectionProblem.NameNotAllowed),
            Tuple.Create(NameTooShort, ConnectionProblem.NameNotAllowed),
            Tuple.Create(NameCharacters, ConnectionProblem.NameNotAllowed),
            Tuple.Create(NameTooLong, ConnectionProblem.NameTooLong),
            Tuple.Create(Banned, ConnectionProblem.Banned),
            Tuple.Create(KickedAndBanned, ConnectionProblem.Banned),
            Tuple.Create(Kicked, ConnectionProblem.Kicked),
            Tuple.Create(OtherVersion, ConnectionProblem.OtherVersion),
            Tuple.Create(TimedOut, ConnectionProblem.ConnectionLost),
            Tuple.Create(ServerStopped, ConnectionProblem.ServerStopped),
        };

        /// <param name="reason">In English</param>
        /// <param name="detail">What stands behind the known part, for example why the host kicked somebody or how long a name may be</param>
        public static ConnectionProblem Find(string reason, out string detail)
        {
            detail = string.Empty;
            if (string.IsNullOrEmpty(reason)) return ConnectionProblem.Other;
            if (reason.StartsWith(Handshake, StringComparison.Ordinal)) reason = reason.Substring(Handshake.Length);

            var known = Known.FirstOrDefault(k => k.Item1.EndsWith(": ") ? reason.StartsWith(k.Item1, StringComparison.Ordinal) : reason == k.Item1);
            if (known == null) return ConnectionProblem.Other;
            detail = reason.Substring(known.Item1.Length).Trim();
            return known.Item2;
        }

        /// <summary>
        /// Whether every server takes this name. How long it may be is a setting of the server.
        /// </summary>
        public static bool IsNameAllowed(string name) => name != null && Regex.IsMatch(name, "^[-_a-zA-Z0-9]+$");
    }
}
