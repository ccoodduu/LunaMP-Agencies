using Newtonsoft.Json.Linq;
using Server.Client;
using Server.Command;
using Server.Reports;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Server.Web
{
    /// <summary>
    /// What a logged-in host can do on the website. Each action gets the JSON body of the request and returns what to tell the host.
    /// </summary>
    public static class HostActions
    {
        private const int MaxTextLength = 250;

        public static readonly IReadOnlyDictionary<string, Func<JObject, string>> All = new Dictionary<string, Func<JObject, string>>
        {
            ["say"] = Say,
            ["kick"] = body => Remove("kick", body, "was kicked"),
            ["ban"] = body => Remove("ban", body, "was banned"),
            ["save"] = Save,
            ["report"] = Report,
            ["stop"] = Stop,
        };

        private static string Say(JObject body)
        {
            var text = Text(body, "text");
            if (text == "") throw new ArgumentException("Type a message first");
            Run("say", text);
            return "Sent";
        }

        private static string Remove(string command, JObject body, string done)
        {
            var player = Text(body, "player");
            if (ClientRetriever.GetClientByName(player) == null) throw new ArgumentException("That player is not online");
            var reason = Text(body, "reason").Replace('"', '\'');
            Run(command, reason == "" ? player : $"{player} \"{reason}\"");
            return $"{player} {done}";
        }

        private static string Save(JObject body)
        {
            Run("backup", "now");
            return "The universe is saved";
        }

        private static string Report(JObject body)
        {
            var file = ReportSystem.BeginByHost(Text(body, "text")) ?? throw new ArgumentException("Another report is being made. Try again in a moment");
            return $"The logs of all games are being collected. In about half a minute they are on the computer of the server: {file}";
        }

        private static string Stop(JObject body)
        {
            // The answer has to reach the browser first.
            _ = Task.Run(async () =>
            {
                await Task.Delay(500);
                await MainServer.ExitAsync();
            });
            return "The server saves the universe and stops";
        }

        private static void Run(string command, string arguments)
        {
            if (!CommandHandler.Commands[command].Func(arguments)) throw new ArgumentException("That did not work. The log says why");
        }

        /// <summary>
        /// One line of text: a line break could forge a line in the log.
        /// </summary>
        private static string Text(JObject body, string name)
        {
            var text = new string(((string)body[name] ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return text.Length > MaxTextLength ? text.Substring(0, MaxTextLength) : text;
        }
    }
}
