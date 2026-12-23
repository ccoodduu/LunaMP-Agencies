using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Server.Discord
{
    /// <summary>
    /// Sends lines to one Discord channel. <see cref="Tell"/> only puts a line in a queue, so Discord can never hold up the server.
    /// The address is a secret. An exception can contain it, so only the kind of an error goes to the log.
    /// </summary>
    public class DiscordWebhook
    {
        private const int MaxWaitingLines = 50;
        private const int MaxMessageLength = 1900;
        private const int MaxTries = 5;
        private static readonly TimeSpan LongestPause = TimeSpan.FromHours(1);
        private static readonly Regex Markup = new Regex(@"[\\*_~`|<>\[\]()#@:]", RegexOptions.Compiled);

        private readonly Uri _address;
        private readonly TimeSpan _pause;
        private readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private readonly Channel<string> _lines = Channel.CreateBounded<string>(new BoundedChannelOptions(MaxWaitingLines) { FullMode = BoundedChannelFullMode.DropOldest });

        /// <param name="pause">Between two messages, and before another try after an error</param>
        public DiscordWebhook(Uri address, TimeSpan pause)
        {
            _address = address;
            _pause = pause;
        }

        /// <summary>
        /// Only Discord's webhooks, or a program on this computer for tests.
        /// </summary>
        public static bool TryParse(string text, out Uri address) =>
            Uri.TryCreate(text?.Trim(), UriKind.Absolute, out address) &&
            (address.Scheme == Uri.UriSchemeHttps && (address.Host == "discord.com" || address.Host == "discordapp.com") && address.AbsolutePath.StartsWith("/api/webhooks/") ||
             address.Scheme == Uri.UriSchemeHttp && address.IsLoopback);

        /// <summary>
        /// A name as Discord should show it: no bold, no links, no mentions.
        /// </summary>
        public static string Plain(string name) => Markup.Replace(name, @"\$0");

        public void Tell(string line) => _lines.Writer.TryWrite(line);

        public async Task RunAsync(CancellationToken token)
        {
            try
            {
                while (await _lines.Reader.WaitToReadAsync(token))
                {
                    if (!await SendAsync(NextMessage(), token)) return;
                    await Task.Delay(_pause, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception e)
            {
                LunaLog.Error($"No more messages to Discord until a restart: {e.GetType().Name}");
            }
        }

        private string NextMessage()
        {
            var lines = new List<string>();
            var length = 0;
            while (_lines.Reader.TryPeek(out var line) && (lines.Count == 0 || length + line.Length < MaxMessageLength) && _lines.Reader.TryRead(out line))
            {
                lines.Add(line.Length > MaxMessageLength ? line.Substring(0, MaxMessageLength) : line);
                length += line.Length + 1;
            }
            return string.Join("\n", lines);
        }

        /// <summary>
        /// Returns false when it makes no sense to go on.
        /// </summary>
        private async Task<bool> SendAsync(string message, CancellationToken token)
        {
            var body = JsonConvert.SerializeObject(new { content = message, allowed_mentions = new { parse = Array.Empty<string>() } });
            var pause = _pause;
            for (var attempt = 1; attempt <= MaxTries; attempt++)
            {
                try
                {
                    using var content = new StringContent(body, Encoding.UTF8, "application/json");
                    using var response = await _http.PostAsync(_address, content, token);
                    if (response.IsSuccessStatusCode) return true;
                    if (response.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        pause = await RequestedPauseAsync(response, token);
                    }
                    else if ((int)response.StatusCode < 500)
                    {
                        LunaLog.Error($"Discord refuses the messages ({(int)response.StatusCode}). Is the WebhookUrl in DiscordSettings.xml right, and does the webhook still exist? No more messages until a restart");
                        return false;
                    }
                }
                catch (Exception e) when (e is HttpRequestException || e is TaskCanceledException && !token.IsCancellationRequested)
                {
                    LunaLog.Debug($"Discord does not answer: {(e as HttpRequestException)?.HttpRequestError.ToString() ?? "timeout"}");
                }

                if (attempt == MaxTries) break;
                await Task.Delay(pause, token);
                pause = pause * 4 < LongestPause ? pause * 4 : LongestPause;
            }

            LunaLog.Warning("Discord did not take a message. The server goes on without it");
            return true;
        }

        private static async Task<TimeSpan> RequestedPauseAsync(HttpResponseMessage response, CancellationToken token)
        {
            var seconds = response.Headers.RetryAfter?.Delta?.TotalSeconds ?? 0;
            try
            {
                seconds = Math.Max(seconds, JObject.Parse(await response.Content.ReadAsStringAsync(token)).Value<double?>("retry_after") ?? 0);
            }
            catch (JsonException) { }
            return TimeSpan.FromSeconds(Math.Clamp(seconds, 1, LongestPause.TotalSeconds));
        }
    }
}
