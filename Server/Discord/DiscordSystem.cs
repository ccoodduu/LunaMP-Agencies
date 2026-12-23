using LmpCommon.Logbook;
using Server.Agency;
using Server.Client;
using Server.Log;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Discord
{
    /// <summary>
    /// What Discord is told: who comes and leaves, and a few events of the mission log.
    /// </summary>
    public static class DiscordSystem
    {
        private static readonly TimeSpan PauseBetweenMessages = TimeSpan.FromSeconds(3);
        private static readonly HashSet<string> Announced = new HashSet<string>();
        private static DiscordWebhook _webhook;

        public static Task RunAsync(CancellationToken token)
        {
            var settings = DiscordSettings.SettingsStore;
            if (string.IsNullOrWhiteSpace(settings.WebhookUrl)) return Task.CompletedTask;
            if (!DiscordWebhook.TryParse(settings.WebhookUrl, out var address))
            {
                LunaLog.Error("The WebhookUrl in DiscordSettings.xml is not the address of a Discord webhook. It starts with https://discord.com/api/webhooks/");
                return Task.CompletedTask;
            }

            if (settings.TellMissions) MissionLogSystem.Added += TellMission;
            _webhook = new DiscordWebhook(address, PauseBetweenMessages);
            LunaLog.Normal("Discord messages are on");
            return _webhook.RunAsync(token);
        }

        public static void PlayerJoined(string player)
        {
            if (_webhook == null || !DiscordSettings.SettingsStore.TellPlayers) return;
            lock (Announced)
            {
                if (!Announced.Add(player)) return;
            }
            _webhook.Tell($"{DiscordWebhook.Plain(player)} is online. {WhoIsOnline()}");
        }

        /// <summary>
        /// Changing the agency, or a short problem with the network, is not worth two messages.
        /// </summary>
        public static void PlayerLeft(string player)
        {
            if (_webhook == null || !DiscordSettings.SettingsStore.TellPlayers) return;
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Max(0, DiscordSettings.SettingsStore.SecondsUntilLeft)));
                lock (Announced)
                {
                    if (ClientRetriever.GetClientByName(player) != null || !Announced.Remove(player)) return;
                }
                _webhook.Tell($"{DiscordWebhook.Plain(player)} left. {WhoIsOnline()}");
            });
        }

        private static void TellMission(MissionLogEntry entry)
        {
            if (AgencyVisibilityStore.Enabled) return;
            var interesting = entry.Kind == MissionLogKind.Docking && entry.OtherPlayer != "" || entry.Kind == MissionLogKind.Landing && entry.First ||
                              entry.Kind == MissionLogKind.Height || entry.Kind == MissionLogKind.Speed;
            if (interesting) _webhook.Tell(entry.Describe(new MissionLogText(), DiscordWebhook.Plain));
        }

        private static string WhoIsOnline()
        {
            var names = ClientRetriever.GetAuthenticatedClients().Select(c => DiscordWebhook.Plain(c.PlayerName)).OrderBy(n => n).ToArray();
            return names.Length == 0 ? "Nobody is online now." : $"Online now: {string.Join(", ", names)}.";
        }
    }
}
