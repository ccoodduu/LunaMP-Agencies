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
    /// that a reader can still follow it. One cleaner is for all files of one part, and only for one thread. It finds what it knows: nobody can promise
    /// that a log has nothing else in it.
    /// </summary>
    public class ReportCleaner
    {
        /// <summary>
        /// A player can write lines into the log of the server, and an expression can take very long for one that is made for it.
        /// </summary>
        private const int LongestLine = 4000;
        private static readonly TimeSpan LongestTime = TimeSpan.FromMilliseconds(200);

        /// <summary>
        /// Not compiled: that happens at the first use, takes longer than a whole log, and counts for the longest time.
        /// </summary>
        private const RegexOptions Options = RegexOptions.CultureInvariant;
        private const string Hidden = "<hidden>";
        private const string User = "<user>";

        /// <summary>
        /// The server puts the name of the agency in brackets before what is only for its members. That is never for whoever reads a report.
        /// </summary>
        private const char AgencyBegins = '[';

        private const string Password = "password|passwort|passwd|passphrase|adgangskode|kodeord|kennwort|(?<![a-z])pwd";

        /// <summary>
        /// What messages about a mod that does not fit call a token is none.
        /// </summary>
        private const string Secret = Password + "|secret|(?<!PublicKey|\\bm)token|webhook|api[ _-]?key|authorization|credential";

        private const string Value = @"(?:""[^""]{0,300}""|'[^']{0,300}'|(?:Bearer|Basic)\s{1,3}\S+|[^\s,;&<>""')\]}]+)";

        /// <summary>
        /// Slashes, also as they stand in an address of the web
        /// </summary>
        private const string Slash = @"(?:[\\/]|%5C|%2F)+";

        /// <summary>
        /// After a password there can also be nothing but a blank, or a word like "is".
        /// </summary>
        private static readonly Regex AfterName = Expression(
            $@"(?<name>(?:(?:{Secret})\w{{0,20}}|(?<![a-z])(?:pass|kode))[""']?\s{{0,3}}[:=]\s{{0,3}}|(?:{Password})\s{{1,3}}(?:(?:is|was|to|er|var|til|ist|war)\s{{1,3}})?){Value}");

        private static readonly Regex InXml = Expression($@"<(?<name>\w{{0,40}}(?:{Secret})\w{{0,40}})>[^<]+</\k<name>>");

        private static readonly Regex InAttribute = Expression(
            $@"(?<name>\b(?:key|name)\s{{0,3}}=\s{{0,3}}[""'][^""'<>]{{0,60}}(?:{Secret})[^""'<>]{{0,60}}[""']\s{{1,5}}value\s{{0,3}}=\s{{0,3}})(?:""[^""]*""|'[^']*')");

        /// <summary>
        /// Those of GitHub, GitLab and Slack, and the ones that say who somebody is
        /// </summary>
        private static readonly Regex KnownToken = Expression(@"(?<=\bBearer\s{1,3})[^\s,;""'<>]+|\b(?:(?:gh[pousr]_|github_pat_|glpat-|xox[abprs]-)[\w-]{10,}|eyJ[\w-]{5,}\.[\w-]{5,}(?:\.[\w-]*)?)");

        /// <summary>
        /// Whoever knows such an address may use it, for example that of a webhook
        /// </summary>
        private static readonly Regex SecretUrl = Expression(
            @"https?://[^\s""'<>]{0,500}?(?:/webhooks?/|[?&][\w-]{0,30}(?:key|token|sig|auth|secret)[\w-]{0,30}=)[^\s""'<>]*");

        private static readonly Regex UserInUrl = Expression(@"(?<=://)[^\s/@:]{1,100}:[^\s/@]{1,100}(?=@)");
        private static readonly Regex EMail = Expression(@"[\w.+-]{1,64}@[\w-]{1,64}(?:\.[\w-]{1,64}){1,5}");

        /// <summary>
        /// A name on Windows can have blanks, and nobody can tell where it ends when no folder follows. Then a little too much is taken out.
        /// </summary>
        private static readonly Regex UserFolder = Expression(
            $@"(?<={Slash}(?:Users|Documents and Settings){Slash})(?:(?:(?!%5C|%2F)(?:[^\\/""'<>|:*?]|'(?=\w))){{1,64}}(?=[\\/]|%5C|%2F)|(?:(?!%5C|%2F)(?:[^\\/""'<>|:*?,;()\[\]]|'(?=\w))){{1,64}})|(?<={Slash}home{Slash})[^\\/\s""'<>|:*?,;()\[\]%]{{1,64}}");

        private static readonly Regex SteamFolder = Expression($@"(?<={Slash}userdata{Slash})\d{{3,20}}");

        /// <summary>
        /// \\nas\games, also with other slashes, with each one doubled, and in the long form of Windows
        /// </summary>
        private static readonly Regex OtherComputer = Expression(
            @"(?<slashes>(?<![\w:\\/])(?:[\\/]{2,4}|[\\/]{2,4}\?[\\/]{1,2}UNC[\\/]{1,2})|(?<=\bfile:)[\\/]{2})(?![?.\\/])[^\\/\s""'<>|:]{1,64}(?=[\\/])");

        private static readonly Regex ServerOfCommandLine = Expression(@"(?<=(?:^|\s)-lmp\s{1,3}|via command line to: |Command line address is invalid: )[^\s,]+");

        /// <summary>
        /// A folder in an address of the web
        /// </summary>
        private static readonly Regex EncodedFolder = Expression(@"(?<=%5C|%2F)(?:(?!%5C|%2F)[^\s&""'<>]){1,100}");

        /// <summary>
        /// Unity's report of a crash
        /// </summary>
        private static readonly Regex RunBy = Expression(@"(?<=\brun by ).+?(?=\.?\s*$)");

        /// <summary>
        /// Mods have versions that look like an address
        /// </summary>
        private static readonly Regex Version4 = Expression(@"(?<![\w.]|version\W{1,3})\d{1,3}(?:\.\d{1,3}){3}(?!\d|\.\d)");

        /// <summary>
        /// Perhaps with a port behind it, which looks like one more group
        /// </summary>
        private static readonly Regex Version6 = Expression(@"(?<![\w:.])(?:[0-9a-f]{0,4}:){2,8}[0-9a-f]{0,5}(?:%\w{1,20})?(?![\w:])");

        /// <summary>
        /// Of a player and of a lobby, in all the ways in which Steam writes them
        /// </summary>
        private static readonly Regex SteamId = Expression(@"(?<!\d)(?:7656119\d{10}|109775\d{12})(?!\d)|\bSTEAM_\d:\d:\d{1,12}|\[U:1:\d{1,12}\]|" +
                                                               @"(?<=(?:steam_?id\d{0,2}|account_?id)[""']?\s{0,3}[:=]\s{0,3}[""']?)\d{3,20}");

        /// <summary>
        /// By this the server recognizes a player on Windows. The same number of digits after a plus or a slash is a version of a program.
        /// </summary>
        private static readonly Regex PlayerId = Expression(@"(?<![\w+/.-])[0-9a-f]{40}(?![\w-])");

        private readonly List<KeyValuePair<string, string>> _words = new List<KeyValuePair<string, string>>();
        private readonly List<string> _users = new List<string>();
        private readonly Dictionary<string, Dictionary<string, int>> _numbers = new Dictionary<string, Dictionary<string, int>>();

        public bool LeaveOutChat { get; set; }

        private static readonly HashSet<string> OwnWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LMP", "KSP", "System", "Server" };

        private static Regex Expression(string pattern) => new Regex(pattern, Options | RegexOptions.IgnoreCase, LongestTime);

        /// <summary>
        /// A name or address that is known to be private is replaced wherever it stands as a word of its own
        /// </summary>
        public void Hide(string word, string shown)
        {
            // Two letters would hit half of the log, and these words are in every other line. A computer or a user can have such a name.
            if (word != null && word.Trim().Length > 2 && !OwnWords.Contains(word.Trim())) _words.Add(new KeyValuePair<string, string>(word.Trim(), shown));
        }

        /// <summary>
        /// The name with which somebody uses the computer. Every folder with this name in its own is taken out, for example D:\Anna Hansen\KSP.
        /// </summary>
        /// <param name="everywhere">Not when it is also the name in the game, without which nobody could read the log</param>
        public void HideUser(string name, bool everywhere)
        {
            if (string.IsNullOrEmpty(name) || name.Trim().Length < 3) return;
            if (OwnWords.Contains(name.Trim())) return;
            _users.Add(name.Trim());
            if (everywhere) Hide(name, User);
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

        /// <summary>
        /// For a line like "clock: 12 s", which a program reads by its first words
        /// </summary>
        public string CleanValue(string line)
        {
            var value = (line ?? "").IndexOf(": ", StringComparison.Ordinal) + 2;
            return value < 2 ? Clean(line) : line.Substring(0, value) + Clean(line.Substring(value));
        }

        public string Clean(string line)
        {
            if (string.IsNullOrEmpty(line)) return line;
            if (IsChat(line, out var from) && (LeaveOutChat || line[from] == AgencyBegins)) return line.Substring(0, from) + "<left out>";

            var leftOut = 0;
            if (line.Length > LongestLine)
            {
                // Half of an address would not be recognized.
                var end = line.LastIndexOf(' ', LongestLine, 200);
                leftOut = line.Length - (end < 0 ? LongestLine : end);
                line = line.Substring(0, line.Length - leftOut);
            }

            var cleaned = TryCleanAll(line) ?? TryCleanAll(line);
            if (cleaned == null) return "<a line that could not be cleaned>";

            return leftOut == 0 ? cleaned : $"{cleaned} <{leftOut} more letters>";
        }

        /// <summary>
        /// A busy computer can take away the time of a harmless line, but seldom twice.
        /// </summary>
        private string TryCleanAll(string line)
        {
            try
            {
                return CleanAll(line);
            }
            catch (RegexMatchTimeoutException)
            {
                return null;
            }
        }

        private string CleanAll(string line)
        {
            var seen = Look(line);
            if (seen.Name) line = CleanSecrets(line);
            if (seen.Folder) line = SteamFolder.Replace(UserFolder.Replace(line, User), m => Numbered("Steam id", m.Value));
            if (seen.Slashes) line = OtherComputer.Replace(line, "${slashes}<computer>");
            foreach (var user in _users) line = ReplaceFolders(line, user);
            if (seen.Encoded) line = EncodedFolder.Replace(line, m => IsOfUser(Uri.UnescapeDataString(m.Value)) ? User : m.Value);
            if (seen.Option) line = ServerOfCommandLine.Replace(line, "<server>");
            foreach (var word in _words) line = Replace(line, word.Key, word.Value);
            if (line.IndexOf("run by ", StringComparison.Ordinal) >= 0) line = RunBy.Replace(line, User);
            if (seen.At) line = EMail.Replace(UserInUrl.Replace(line, Hidden), "<e-mail>");
            if (seen.Dots) line = Version4.Replace(line, m => Address(m.Value) ?? m.Value);
            if (seen.Colons) line = Version6.Replace(line, m => AddressAndPort(m.Value));
            if (seen.SteamId || seen.LongNumber) line = SteamId.Replace(line, m => Numbered("Steam id", m.Value));
            return seen.LongNumber ? PlayerId.Replace(line, m => Numbered("player id", m.Value)) : line;
        }

        private bool IsOfUser(string folder) => _users.Exists(user => Replace(folder, user, "") != folder);

        private static string CleanSecrets(string line)
        {
            line = SecretUrl.Replace(line, "<secret address>");
            line = InXml.Replace(line, $"<${{name}}>{Hidden}</${{name}}>");
            line = InAttribute.Replace(line, $"${{name}}\"{Hidden}\"");
            line = KnownToken.Replace(line, Hidden);
            return AfterName.Replace(line, $"${{name}}{Hidden}");
        }

        /// <summary>
        /// Only the server writes down what is said. What the host types there without a command is said, too.
        /// </summary>
        private static bool IsChat(string line, out int textBegins)
        {
            foreach (var sign in new[] { "][Chat]: ", "][LMP]: Broadcasting ", "][LMP]: Command input: " })
            {
                var place = line.IndexOf(sign, 0, Math.Min(line.Length, 60), StringComparison.Ordinal);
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
            public bool Name, Folder, Slashes, Encoded, Option, At, Dots, Colons, SteamId, LongNumber;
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
                switch (c)
                {
                    case '@': seen.At = true; break;
                    case '.': if (i > 0 && i + 1 < line.Length && char.IsDigit(line[i - 1]) && char.IsDigit(line[i + 1])) dots++; break;
                    case ':': colons += i > 0 && line[i - 1] == ':' ? 7 : 1; break;
                    case '\\': case '/': seen.Slashes |= i + 1 < line.Length && (line[i + 1] == '\\' || line[i + 1] == '/'); break;
                    case '%': seen.Encoded |= Follows(line, i, "%5C") || Follows(line, i, "%2F"); break;
                    case '-': seen.Option |= Follows(line, i, "-lmp"); break;
                    case '[': seen.SteamId |= Follows(line, i, "[U:1:"); break;
                    case 'u': case 'U': seen.Folder |= Follows(line, i, "users") || Follows(line, i, "userdata"); break;
                    case 'h': case 'H': seen.Folder |= Follows(line, i, "home"); break;
                    case 'C': seen.Option |= Follows(line, i, "Command line address"); break;
                    case 'v': seen.Option |= Follows(line, i, "via command line to: "); break;
                    case 'd': case 'D': seen.Folder |= Follows(line, i, "documents and"); break;
                    case 's': case 'S': seen.SteamId |= Follows(line, i, "steam"); break;
                    case 'a': case 'A': seen.SteamId |= Follows(line, i, "account"); break;
                }

                if (!seen.Name) seen.Name = MayBeSecret(line, i, c);
            }

            seen.Dots = dots >= 3;
            seen.Colons = colons >= 7;
            return seen;
        }

        private static bool MayBeSecret(string line, int i, char c)
        {
            switch (c)
            {
                case 'p': case 'P': return Follows(line, i, "pass") || Follows(line, i, "pwd");
                case 's': case 'S': return Follows(line, i, "secret") || Follows(line, i, "sig");
                case 't': case 'T': return Follows(line, i, "token");
                case 'w': case 'W': return Follows(line, i, "webhook");
                case 'b': case 'B': return Follows(line, i, "bearer");
                case 'k': case 'K': return Follows(line, i, "key") || Follows(line, i, "kode") || Follows(line, i, "kennwort");
                case 'a': case 'A': return Follows(line, i, "auth") || Follows(line, i, "adgangskode");
                case 'c': case 'C': return Follows(line, i, "credential");
                case 'g': case 'G': return Follows(line, i, "gh") || Follows(line, i, "github_pat_") || Follows(line, i, "glpat-");
                case 'e': case 'E': return Follows(line, i, "eyJ");
                case 'x': case 'X': return Follows(line, i, "xox");
                default: return false;
            }
        }

        private static bool Follows(string line, int at, string word) => string.Compare(line, at, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0;

        private string AddressAndPort(string text)
        {
            var hidden = Address(text);
            if (hidden != null) return hidden;
            var port = text.LastIndexOf(':');
            hidden = ushort.TryParse(text.Substring(port + 1), out _) ? Address(text.Substring(0, port)) : null;
            return hidden == null ? text : hidden + text.Substring(port);
        }

        /// <summary>
        /// Null when it is no address, or one that everybody has
        /// </summary>
        private string Address(string text)
        {
            if (!IPAddress.TryParse(text, out var address) || IPAddress.IsLoopback(address)) return null;
            var bytes = address.GetAddressBytes();
            var isNone = address.AddressFamily == AddressFamily.InterNetwork
                ? IsVersion(bytes) || address.Equals(IPAddress.Broadcast)
                : address.Equals(IPAddress.IPv6Any);
            return isNone ? null : Numbered("address", address.ToString());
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

        private static bool IsWord(string line, int begin, int end) =>
            (begin == 0 || !char.IsLetterOrDigit(line[begin - 1])) && (end == line.Length || !char.IsLetterOrDigit(line[end]));

        private static string Replace(string line, string word, string shown)
        {
            var found = line.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (found < 0) return line;

            var clean = new StringBuilder();
            var from = 0;
            for (; found >= 0; found = line.IndexOf(word, found + word.Length, StringComparison.OrdinalIgnoreCase))
            {
                if (!IsWord(line, found, found + word.Length)) continue;
                clean.Append(line, from, found - from).Append(shown);
                from = found + word.Length;
            }

            return clean.Append(line, from, line.Length - from).ToString();
        }

        /// <summary>
        /// Between two slashes the whole name of the folder goes. After the last one other words can follow, so there only the name goes and what looks
        /// like the rest of it, but not in "x.png by Anna".
        /// </summary>
        private static string ReplaceFolders(string line, string user)
        {
            for (var found = line.IndexOf(user, StringComparison.OrdinalIgnoreCase); found >= 0;)
            {
                var after = found + user.Length;
                var begin = line.LastIndexOfAny(BesideFolders, found) + 1;
                var end = line.IndexOfAny(BesideFolders, after);
                var isInside = end >= 0 && (line[end] == '\\' || line[end] == '/');
                if (IsWord(line, found, after) && IsFolder(line, begin) && (isInside || line.IndexOf('.', begin, found - begin) < 0))
                {
                    if (!isInside) (begin, end) = (found, after + RestOfName.Match(line, after).Length);
                    line = line.Substring(0, begin) + User + line.Substring(end);
                    after = begin + User.Length;
                }

                found = after >= line.Length ? -1 : line.IndexOf(user, after, StringComparison.OrdinalIgnoreCase);
            }

            return line;
        }

        private static readonly Regex RestOfName = new Regex(@"\G(?:[ ._-]\p{Lu}[\w-]{0,40}){0,4}", Options, LongestTime);

        private static readonly char[] BesideFolders = @"\/""'<>|:*?".ToCharArray();

        /// <summary>
        /// "2/3 of Anna" is none. A path with slashes begins with one or with a drive.
        /// </summary>
        private static bool IsFolder(string line, int begin)
        {
            if (begin == 0 || line[begin - 1] != '/') return begin > 0 && line[begin - 1] == '\\';
            var drive = line.LastIndexOf(":/", begin - 1, StringComparison.Ordinal);
            if (drive > 0 && char.IsLetter(line[drive - 1]) && line.IndexOfAny(new[] { '"', '<', '>', '|' }, drive, begin - drive) < 0) return true;
            var token = line.LastIndexOfAny(new[] { ' ', '\t', '"', '\'', '(', '=' }, begin - 1) + 1;
            return line[token] == '/';
        }
    }
}
