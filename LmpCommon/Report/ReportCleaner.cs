using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace LmpCommon.Report
{
    /// <summary>
    /// Takes out of the lines of a log what does not belong in the hands of somebody else. The same address or Steam id gets the same number, so
    /// that a reader can still follow it. One cleaner is for all files of one part, and only for one thread.
    /// </summary>
    public class ReportCleaner
    {
        private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        private const string Hidden = "<hidden>";

        /// <summary>
        /// The server puts the name of the agency in brackets before what is only for its members. That is never for whoever reads a report.
        /// </summary>
        private const char AgencyBegins = '[';

        /// <summary>
        /// The word after "password=" and the like, also in quotation marks
        /// </summary>
        private static readonly Regex AfterName = new Regex(
            @"(?<name>[\w-]*(?:password|passwort|passwd|adgangskode|secret|token|webhook|api[_-]?key|authorization|credential)\w*[""']?\s*[:=]\s*)" +
            @"(?:""[^""]*""|'[^']*'|(?:Bearer|Basic)\s+\S+|[^\s,;&<>""')\]}]+)", Options | RegexOptions.IgnoreCase);

        /// <summary>
        /// These are in the messages about a mod that does not fit
        /// </summary>
        private static readonly Regex ProgramToken = new Regex(@"^(?:PublicKeyToken|mtoken)\b", Options | RegexOptions.IgnoreCase);

        private static readonly Regex InXml = new Regex(
            @"<(?<name>\w*(?:password|secret|token|webhook|apikey)\w*)>[^<]+</\k<name>>", Options | RegexOptions.IgnoreCase);

        /// <summary>
        /// Whoever knows such an address may use it, for example that of a webhook
        /// </summary>
        private static readonly Regex SecretUrl = new Regex(
            @"https?://[^\s""'<>]*(?:/webhooks?/|[?&][\w-]*(?:key|token|sig|auth|secret)[\w-]*=)[^\s""'<>]*", Options | RegexOptions.IgnoreCase);

        private static readonly Regex UserInUrl = new Regex(@"(?<=://)[^\s/@:]+:[^\s/@]+(?=@)", Options);

        /// <summary>
        /// A name may contain blanks, but then a folder has to follow
        /// </summary>
        private static readonly Regex UserFolder = new Regex(
            @"(?<=[\\/](?:Users|home|Documents and Settings)[\\/]+)(?:[^\\/""'<>|:*?]{1,64}(?=[\\/])|[^\\/\s""'<>|:*?,;]+)", Options | RegexOptions.IgnoreCase);

        /// <summary>
        /// Unity's report of a crash
        /// </summary>
        private static readonly Regex RunBy = new Regex(@"(?<=\brun by ).+?(?=\.?\s*$)", Options);

        /// <summary>
        /// Mods have versions that look like an address
        /// </summary>
        private static readonly Regex Version4 = new Regex(@"(?<![\w.]|version\W{1,3})\d{1,3}(?:\.\d{1,3}){3}(?!\d|\.\d)", Options | RegexOptions.IgnoreCase);

        private static readonly Regex Version6 = new Regex(@"(?<![\w:.])(?:[0-9a-fA-F]{0,4}:){2,7}[0-9a-fA-F]{0,4}(?:%\w+)?(?![\w:])", Options);
        private static readonly Regex EMail = new Regex(@"[\w.+-]+@[\w-]+(?:\.[\w-]+)+", Options);

        /// <summary>
        /// Of a player and of a lobby
        /// </summary>
        private static readonly Regex SteamId = new Regex(@"(?<!\d)(?:7656119\d{10}|109775\d{12})(?!\d)", Options);

        /// <summary>
        /// By this the server recognizes a player on Windows. The same number of digits after a plus or a slash is a version of a program.
        /// </summary>
        private static readonly Regex PlayerId = new Regex(@"(?<![\w+/.-])[0-9a-fA-F]{40}(?![\w-])", Options);

        private readonly List<KeyValuePair<string, string>> _words = new List<KeyValuePair<string, string>>();
        private readonly Dictionary<string, Dictionary<string, int>> _numbers = new Dictionary<string, Dictionary<string, int>>();

        public bool LeaveOutChat { get; set; }

        /// <summary>
        /// A name or address that is known to be private is replaced wherever it stands as a word of its own
        /// </summary>
        public void Hide(string word, string shown)
        {
            // Two letters would hit half of the log.
            if (word != null && word.Trim().Length > 2) _words.Add(new KeyValuePair<string, string>(word.Trim(), shown));
        }

        /// <summary>
        /// Taking out an ordinary word would show a reader which one the password is.
        /// </summary>
        public void HidePassword(string password)
        {
            foreach (var letter in password ?? "")
            {
                if (char.IsLetter(letter)) continue;
                Hide(password, Hidden);
                return;
            }
        }

        public string Clean(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            if (IsChat(line, out var from) && (LeaveOutChat || line[from] == AgencyBegins)) return line.Substring(0, from) + "<left out>";

            foreach (var word in _words) line = Replace(line, word.Key, word.Value);
            var seen = Look(line);
            if (seen.Name) line = CleanNames(line);
            if (seen.Folder) line = UserFolder.Replace(line, "<user>");
            if (line.IndexOf("run by ", StringComparison.Ordinal) >= 0) line = RunBy.Replace(line, "<user>");
            if (seen.At) line = EMail.Replace(UserInUrl.Replace(line, Hidden), "<e-mail>");
            if (seen.Dots) line = Version4.Replace(line, m => Address(m.Value));
            if (seen.Colons) line = Version6.Replace(line, m => Address(m.Value));
            if (!seen.LongNumber) return line;
            line = SteamId.Replace(line, m => Numbered("Steam id", m.Value));
            return PlayerId.Replace(line, m => Numbered("player id", m.Value));
        }

        private static string CleanNames(string line)
        {
            line = SecretUrl.Replace(line, "<secret address>");
            line = InXml.Replace(line, $"<${{name}}>{Hidden}</${{name}}>");
            return AfterName.Replace(line, m => ProgramToken.IsMatch(m.Value) ? m.Value : m.Groups["name"].Value + Hidden);
        }

        /// <summary>
        /// Only the server writes down what is said. What the host types there without a command is said, too.
        /// </summary>
        private static bool IsChat(string line, out int textBegins)
        {
            foreach (var sign in new[] { "][Chat]: ", "][LMP]: Broadcasting ", "][LMP]: Command input: " })
            {
                var place = line.IndexOf(sign, StringComparison.Ordinal);
                if (place < 0 || place > 20) continue;
                textBegins = place + sign.Length;
                if (textBegins == line.Length) return false;
                return string.CompareOrdinal(line, textBegins, "/", 0, 1) != 0 || string.CompareOrdinal(line, textBegins, "/say", 0, 4) == 0;
            }

            textBegins = 0;
            return false;
        }

        private struct Seen
        {
            public bool Name, Folder, At, Dots, Colons, LongNumber;
        }

        /// <summary>
        /// A log has a hundred thousand lines, and most have nothing to clean. This is much faster than all the expressions.
        /// </summary>
        private static Seen Look(string line)
        {
            var seen = new Seen();
            int dots = 0, colons = 0, digits = 0;
            for (var i = 0; i < line.Length; i++)
            {
                var c = line[i];
                digits = c >= '0' && c <= '9' || c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F' ? digits + 1 : 0;
                if (digits == 17) seen.LongNumber = true;
                if (c == '@') seen.At = true;
                else if (c == '.' && i > 0 && i + 1 < line.Length && char.IsDigit(line[i - 1]) && char.IsDigit(line[i + 1])) dots++;
                else if (c == ':') colons += i > 0 && line[i - 1] == ':' ? 7 : 1;
                else if (c == '\\' || c == '/') seen.Folder |= Follows(line, i + 1, "users") || Follows(line, i + 1, "home") || Follows(line, i + 1, "documents and");
                else if (!seen.Name) seen.Name = MayBeSecret(line, i, c);
            }

            seen.Dots = dots >= 3;
            seen.Colons = colons >= 7;
            return seen;
        }

        private static bool MayBeSecret(string line, int i, char c)
        {
            switch (c)
            {
                case 'p': case 'P': return Follows(line, i, "passw");
                case 's': case 'S': return Follows(line, i, "secret") || Follows(line, i, "sig");
                case 't': case 'T': return Follows(line, i, "token");
                case 'w': case 'W': return Follows(line, i, "webhook");
                case 'k': case 'K': return Follows(line, i, "key");
                case 'a': case 'A': return Follows(line, i, "auth") || Follows(line, i, "adgangskode");
                case 'c': case 'C': return Follows(line, i, "credential");
                default: return false;
            }
        }

        private static bool Follows(string line, int at, string word) => string.Compare(line, at, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0;

        private string Address(string text)
        {
            if (!IPAddress.TryParse(text, out var address) || IPAddress.IsLoopback(address)) return text;
            var bytes = address.GetAddressBytes();
            var isNone = address.AddressFamily == AddressFamily.InterNetwork
                ? IsVersion(bytes) || address.Equals(IPAddress.Broadcast)
                : address.Equals(IPAddress.IPv6Any);
            return isNone ? text : Numbered("address", address.ToString());
        }

        /// <summary>
        /// No computer has an address that begins with 0, and hardly any one that ends with it. The mods of a player are worth knowing.
        /// </summary>
        private static bool IsVersion(byte[] address) => address[0] == 0 || address[0] < 30 && address[3] == 0;

        private string Numbered(string kind, string what)
        {
            if (!_numbers.TryGetValue(kind, out var known)) _numbers[kind] = known = new Dictionary<string, int>();
            if (!known.TryGetValue(what, out var number)) known[what] = number = known.Count + 1;
            return $"<{kind} {number}>";
        }

        private static string Replace(string line, string word, string shown)
        {
            var found = line.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (found < 0) return line;

            var clean = new StringBuilder();
            var from = 0;
            for (; found >= 0; found = line.IndexOf(word, found + word.Length, StringComparison.OrdinalIgnoreCase))
            {
                var end = found + word.Length;
                if (found > 0 && char.IsLetterOrDigit(line[found - 1]) || end < line.Length && char.IsLetterOrDigit(line[end])) continue;
                clean.Append(line, from, found - from).Append(shown);
                from = end;
            }

            return clean.Append(line, from, line.Length - from).ToString();
        }
    }
}
