namespace LmpClient.Localization.Structures
{
    /// <summary>
    /// {0} is the name of a player, of a file or the reason why it failed. In <see cref="Refused"/> it is a number of seconds.
    /// </summary>
    public class ReportText
    {
        public string Title { get; set; } = "Report a problem";
        public string Button { get; set; } = "Report a problem (F8)";
        public string WhatHappened { get; set; } = "What went wrong? What did you do just before?";
        public string WhatIsInIt { get; set; } = "The report has the end of the logs of all games and of the server, also of the session before, the mods, the settings and a picture of each screen. Passwords, internet addresses and user names in paths are looked for and taken out. Nothing is sent to the internet: you get a file that you can send to whoever looks for the fault.";
        public string Make { get; set; } = "Make the report";
        public string NotConnected { get; set; } = "You are not on a server, so the report has only the logs of your own game.";

        public string AfterCrash { get; set; } = "KSP did not end properly the last time. A report helps to find out why. What did you do just before?";
        public string MakeNow { get; set; } = "Now, only with my logs";
        public string MakeWhenBack { get; set; } = "When I am on the server again, with the logs of all";
        public string WillBeMade { get; set; } = "The report is made as soon as you are on a server.";
        public string No { get; set; } = "No";

        public string BeingMade { get; set; } = "The report is being made. This can take a minute, and you can play on.";
        public string Server { get; set; } = "The server";
        public string Host { get; set; } = "The host";
        public string Arrived { get; set; } = "there";
        public string Refused { get; set; } = "Somebody made a report just now. You can make another one in {0} s.";
        public string OneIsBeingMade { get; set; } = "Somebody is making a report right now. Try again in a few minutes.";
        public string YourLogsAreInIt { get; set; } = "Your logs are in that one, too.";
        public string Failed { get; set; } = "The report could not be made: {0}";

        public string Ready { get; set; } = "The report is ready. Send this file to whoever looks for the fault:";
        public string ReadyIn { get; set; } = "The report is ready: {0}";
        public string OpenFolder { get; set; } = "Open the folder";
        public string Close { get; set; } = "Close";
        public string StaysOnServer { get; set; } = "On this server you do not see the craft of other agencies, so the logs of the others stay on the computer of the server, in the folder Reports: {0}. Ask the host for that file, too.";
        public string NotOnServer { get; set; } = "On this server you do not see the craft of other agencies, so the logs of the others stay on the computer of the server. It could not write them down.";
        public string StaysInFolder { get; set; } = "All reports stay in this folder until you delete them. Look into the zip before you give it to somebody you do not know: nobody can promise that everything private was found.";
        public string Declined { get; set; } = "{0} does not share the log.";
        public string PartFailed { get; set; } = "{0}: the part could not be made. The log of that computer says why.";
        public string Gone { get; set; } = "{0}: the connection ended before the log was there. If the game crashed, it offers a report of its own at its next start.";
        public string Silent { get; set; } = "{0}: no log came in time.";

        public string YouShare { get; set; } = "{0} makes a report of a problem. Your game adds its log, also of the session before, your mods and settings, and a picture of the screen, without the passwords and addresses that it finds. The options turn this off, also now.";
        public string YouShared { get; set; } = "Before your game ended the last time, {0} made a report of a problem. Your game added its log, your mods and settings, without the passwords and addresses that it found.";
        public string YouShareNothing { get; set; } = "{0} makes a report of a problem. Your game adds nothing, as you chose in the options.";
        public string Share { get; set; } = "Add my log and a picture of my screen to the reports of others";
        public string WithoutChat { get; set; } = "Leave the chat out of reports, for everybody until the server restarts";
    }
}
