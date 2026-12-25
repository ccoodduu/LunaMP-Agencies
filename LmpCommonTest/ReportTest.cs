using LmpCommon.Report;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LmpCommonTest
{
    /// <summary>
    /// What leaves a computer in a report, and what must not
    /// </summary>
    [TestClass]
    public class ReportTest
    {
        [DataTestMethod]
        [DataRow(@"[LOG 20:01:02.345] Load(Texture): C:\Users\Anna Hansen\AppData\x.png", @"[LOG 20:01:02.345] Load(Texture): C:\Users\<user>\AppData\x.png")]
        [DataRow(@"cannot write C:\Users\Anna: access denied", @"cannot write C:\Users\<user>: access denied")]
        [DataRow(@"C:/Users/Anna/KSP/KSP.log and C:\\users\\Anna\\x", @"C:/Users/<user>/KSP/KSP.log and C:\\users\\<user>\\x")]
        [DataRow("[16:07:28][LMP]: Server Data Directory: /home/anna/server", "[16:07:28][LMP]: Server Data Directory: /home/<user>/server")]
        [DataRow(@"D:\KSP\KSP_x64.exe, run by Anna Hansen.", @"D:\KSP\KSP_x64.exe, run by <user>.")]
        [DataRow("[LMP]: Connecting to 84.23.7.11 port 8800", "[LMP]: Connecting to <address 1> port 8800")]
        [DataRow("New client Connection from ::ffff:84.23.7.11:59791", "New client Connection from ::ffff:<address 1>:59791")]
        [DataRow("[LMP]: Connected to [2001:db8:0:1::5]:8800", "[LMP]: Connected to [<address 1>]:8800")]
        [DataRow("Detected NAT addresses: 192.168.1.20, fe80::1c2d:3e4f%12", "Detected NAT addresses: <address 1>, <address 2>")]
        [DataRow("Joining 76561198012345678 in lobby 109775241234567890", "Joining <Steam id 1> in lobby <Steam id 2>")]
        [DataRow("76561198012345678 from 84.23.7.11", "<Steam id 1> from <address 1>")]
        [DataRow("Client Anna (3f2a9c0d1e4b5a69788796a5b4c3d2e1f0a9b8c7) handshake successful", "Client Anna (<player id 1>) handshake successful")]
        [DataRow("Command: AdminPassword=kerbal and more", "Command: AdminPassword=<hidden> and more")]
        [DataRow("{\"password\": \"two words\", \"name\": \"x\"}", "{\"password\": <hidden>, \"name\": \"x\"}")]
        [DataRow("<Password>two words</Password><Port>8800</Port>", "<Password><hidden></Password><Port>8800</Port>")]
        [DataRow("Nat introduction success. Token: 1234-abcd", "Nat introduction success. Token: <hidden>")]
        [DataRow("Authorization: Bearer abc.def", "Authorization: <hidden>")]
        [DataRow("POST https://discord.com/api/webhooks/123/abc-DEF failed", "POST <secret address> failed")]
        [DataRow("GET https://example.com/x?a=1&api_key=abc 401", "GET <secret address> 401")]
        [DataRow("https://anna:abc@example.com/x", "https://<hidden>@example.com/x")]
        [DataRow("Mail to anna.hansen@example.com please", "Mail to <e-mail> please")]
        [DataRow("[LMP]: Connected to 2a02:aa7:4600:1:211:22ff:fe33:4455:8800", "[LMP]: Connected to <address 1>:8800")]
        [DataRow("New client Connection from [2a02:aa7:4600:1:211:22ff:fe33:4455]:51823", "New client Connection from [<address 1>]:51823")]
        [DataRow("New client Connection from 2a02:aa7::4455:51823, fe80::1c2d:3e4f%12:8800", "New client Connection from <address 1>:51823, <address 2>%12:8800")]
        [DataRow("Friend STEAM_0:1:12345678 is [U:1:24691356]", "Friend <Steam id 1> is <Steam id 2>")]
        [DataRow(@"C:\Program Files (x86)\Steam\userdata\24691356\220200\remote", @"C:\Program Files (x86)\Steam\userdata\<Steam id 1>\220200\remote")]
        [DataRow(@"Working folder C:\Users\Anna Hansen", @"Working folder C:\Users\<user>")]
        [DataRow(@"C:\Users\Anna.FIRMA\AppData, C:\Users\Anna Hansen (denied)", @"C:\Users\<user>\AppData, C:\Users\<user>(denied)")]
        [DataRow("url=file%3A%2F%2FC%3A%5CUsers%5CAnna%20Hansen%5Cx.png", "url=file%3A%2F%2FC%3A%5CUsers%5C<user>%5Cx.png")]
        [DataRow(@"Cannot open \\ANNAS-NAS\games\KSP", @"Cannot open \\<computer>\games\KSP")]
        [DataRow("Args: KSP_x64.exe -lmp lmp://anna.example.net:8800 -batchmode", "Args: KSP_x64.exe -lmp <server> -batchmode")]
        [DataRow("[LMP]: Connecting via command line to: anna.example.net, port: 8800", "[LMP]: Connecting via command line to: <server>, port: 8800")]
        [DataRow("password hunter22", "password <hidden>")]
        [DataRow("x.exe -password x -y", "x.exe -password <hidden> -y")]
        [DataRow("The password is hunter22, says Anna", "The password is <hidden>, says Anna")]
        [DataRow("pwd=hunter22;db_pass=hunter23&pass: hunter24", "pwd=<hidden>;db_pass=<hidden>&pass: <hidden>")]
        [DataRow("Kodeord: hunter22 Kennwort:hunter23 adgangskode=hunter24", "Kodeord: <hidden> Kennwort:<hidden> adgangskode=<hidden>")]
        [DataRow("<add key=\"Password\" value=\"two words\" />", "<add key=\"Password\" value=\"<hidden>\" />")]
        [DataRow("using ghp_0123456789abcdefABCDEF0123456789abcd", "using <hidden>")]
        [DataRow("Cookie eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJBbm5hIn0.dBjftJeZ4CVP_mB92K27uhbUJU1p1r end", "Cookie <hidden> end")]
        [DataRow("Cannot open //nas/games/KSP", "Cannot open //<computer>/games/KSP")]
        [DataRow(@"{""path"": ""\\\\nas\\games""}", @"{""path"": ""\\\\<computer>\\games""}")]
        [DataRow(@"Cannot open \\?\UNC\nas\games\KSP", @"Cannot open \\?\UNC\<computer>\games\KSP")]
        [DataRow("file://nas/games/KSP, file:///home/anna/x", "file://<computer>/games/KSP, file:///home/<user>/x")]
        [DataRow(@"at C:\Users\O'Brien\KSP and 'C:\Users\O'Brien'", @"at C:\Users\<user>\KSP and 'C:\Users\<user>'")]
        [DataRow("steamid=24691356 AccountID: 24691356, \"steamId3\": 24691356", "steamid=<Steam id 1> AccountID: <Steam id 1>, \"steamId3\": <Steam id 1>")]
        [DataRow("Header Bearer hunter22", "Header Bearer <hidden>")]
        [DataRow("api key: hunter22, kode:hunter23, Kode = hunter24", "api key: <hidden>, kode:<hidden>, Kode = <hidden>")]
        [DataRow("[LMP]: Command line address is invalid: anna.example.net:x", "[LMP]: Command line address is invalid: <server>")]
        public void PrivateThingsAreTakenOut(string line, string expected) => Assert.AreEqual(expected, new ReportCleaner().Clean(line));

        /// <summary>
        /// Without these a log is worth little.
        /// </summary>
        [DataTestMethod]
        [DataRow("[LMP]: Connected to 127.0.0.1:8931")]
        [DataRow("Starting 'gametest' on Address 0.0.0.0 Port 8800... ")]
        [DataRow("Listening on [::]:8800 and [::1]:8800")]
        [DataRow("Kerbal Space Program - 1.12.5.3190 (WindowsPlayer x64) en-us")]
        [DataRow("0Harmony v2.2.1.0 / v2.2.1.0")]
        [DataRow("LmpTestHarness v1.0.0.0 / v1.0.0+d170c40f6d82715b0e9a8abb7341ac4d7f01398f")]
        [DataRow("redirect: LmpClient, Version=0.30.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089 => System.Xml, Version=4.0.0.0")]
        [DataRow("  FreeIva    0.2.20.2    0.2.20.2    0.2    7ea03bd7f1ef24897f4e2524283145b1788b5414cacd21ed5d0a3c70fbe79c94")]
        [DataRow("[LOG 00:01:53.970] [Firefly] 1.0.6.0")]
        [DataRow("Could not load System.Xml.Linq.dll mtoken: 0x0a00011d")]
        [DataRow("Harmony id=LunaMultiplayer, version: 2.2.2.0")]
        [DataRow("TypeLoadException: Could not resolve type with token 01000076 (from typeref)")]
        [DataRow("[LOG 16:07:36.730] ActionCanvas MASK: 3458764513820540928")]
        [DataRow("[LMP]: Vessel 0b719b64-05a0-4b73-aab7-0ccf99c6bbc4 at 16:08:29")]
        [DataRow("Config(@PART[*]:NEEDS[!Waterfall]) LunaMultiplayer/Patches/x/@PART[*]:NEEDS[!Waterfall]")]
        [DataRow("[Agency] Connect player=Anna agency=Shared Base")]
        [DataRow("compass: 90, bypass=1, 3 passengers, Signal: 0.95, Keyboard: Danish")]
        [DataRow("Harmony at home: loaded 2/3 of the users")]
        [DataRow("GET https://example.com/a//b/c 404, // see GameData//Squad/x, fejlkode: 5")]
        [DataRow(@"Cannot open \\.\pipe\x or \\?\C:\KSP\x")]
        public void WhatHelpsStays(string line) => Assert.AreEqual(line, new ReportCleaner().Clean(line));

        [TestMethod]
        public void KnownNamesAreTakenOutAsWordsAndTheSameAddressKeepsItsNumber()
        {
            var cleaner = new ReportCleaner();
            cleaner.Hide("ANNAS-PC", "<computer>");
            cleaner.Hide("anna.example.net", "<server>");
            cleaner.Hide("gametest-PlayerA", "<id of Anna>");
            cleaner.Hide("AB", "<nothing>");
            Assert.AreEqual(@"\\<computer>\share, <server>:8800", cleaner.Clean(@"\\Annas-PC\share, anna.example.net:8800"));
            Assert.AreEqual("actor=<id of Anna> gametest-PlayerAB AB", cleaner.Clean("actor=gametest-PlayerA gametest-PlayerAB AB"));
            Assert.AreEqual("<address 1> <address 2> <address 1>", cleaner.Clean("10.0.0.7 10.0.0.8 10.0.0.7"));
            Assert.AreEqual("from <address 2>", cleaner.Clean("from 10.0.0.8"));
        }

        /// <summary>
        /// Anna Hansen's login name is Anna, and so is her name in the game.
        /// </summary>
        [DataTestMethod]
        [DataRow(@"C:\Users\Anna Hansen\x.png by Anna", @"C:\Users\<user>\x.png by Anna")]
        [DataRow(@"D:\Games of Anna Hansen\KSP\x.png", @"D:\<user>\KSP\x.png")]
        [DataRow(@"D:/Anna/KSP/x.png and /media/anna/x", @"D:/<user>/KSP/x.png and /media/<user>/x")]
        [DataRow(@"\\NAS\anna$\KSP", @"\\<computer>\<user>\KSP")]
        [DataRow(@"D:\Annabel\KSP", @"D:\Annabel\KSP")]
        [DataRow(@"Cannot find D:\Anna Hansen or D:\Games of Anna Hansen, sorry", @"Cannot find D:\<user> or D:\Games of <user>, sorry")]
        [DataRow("Anna flies 2/3 of Anna's craft, stage 1/Anna", "Anna flies 2/3 of Anna's craft, stage 1/Anna")]
        [DataRow("url=D%3A%5CAnna%20Hansen%5CKSP%5Cx.png", "url=D%3A%5C<user>%5CKSP%5Cx.png")]
        public void FoldersWithTheNameOfTheUserAreTakenOut(string line, string expected)
        {
            var cleaner = new ReportCleaner();
            cleaner.HideUser("Anna", false);
            Assert.AreEqual(expected, cleaner.Clean(line));
        }

        [TestMethod]
        public void AnotherNameOfTheUserIsTakenOutEverywhere()
        {
            var cleaner = new ReportCleaner();
            cleaner.HideUser("anhan", true);
            cleaner.Hide("FIRMA", "<computer>");
            Assert.AreEqual(@"<computer>\<user> in D:\<user>\x", cleaner.Clean(@"FIRMA\anhan in D:\AnHan.FIRMA\x"));
        }

        /// <summary>
        /// Somebody can have such a name on the computer, and tools/report.py reads about.txt by the first words of its lines.
        /// </summary>
        [DataTestMethod]
        [DataRow("server")]
        [DataRow("SYSTEM")]
        [DataRow("lmp")]
        [DataRow("clock")]
        public void ANameThatIsAlsoOneOfOurWordsLeavesThem(string name)
        {
            var cleaner = new ReportCleaner();
            cleaner.HideUser(name, true);
            cleaner.Hide(name, "<computer>");
            foreach (var line in new[] { "clock of the server is ahead by: 0.123 s", "system: Windows 11", "part of: the server", "players:", "" })
                Assert.AreEqual(line, cleaner.CleanValue(line));
            foreach (var line in new[] { "[LMP]: Server started", "could not load System.Xml", @"D:\KSP\System\Server\LMP" }) Assert.AreEqual(line, cleaner.Clean(line));
            Assert.AreEqual(@"error: C:\Users\<user>\x", cleaner.CleanValue($@"error: C:\Users\{name}\x"));
        }

        /// <summary>
        /// A player writes such lines into the chat to stop the report of the server. It took minutes.
        /// </summary>
        [DataTestMethod]
        [DataRow("password")]
        [DataRow("a")]
        [DataRow("a@")]
        [DataRow("http://")]
        [DataRow("C:/Users/")]
        [DataRow("1:")]
        [DataRow("1.")]
        [DataRow("key=\"")]
        [DataRow("<password>")]
        [DataRow("eyJ")]
        [DataRow("x-")]
        [DataRow("%5C")]
        [DataRow("\\")]
        [DataRow("token ")]
        [DataRow("Bearer ")]
        [DataRow("//a")]
        [DataRow("%5Ca")]
        [DataRow("C:/Users/a' ")]
        [DataRow("steamid")]
        public void NoLineTakesLong(string again)
        {
            var line = "[16:08:29][Chat]: Eve: " + string.Concat(Enumerable.Repeat(again, 60000 / again.Length)) + "@ :: password token users";
            var cleaner = new ReportCleaner();
            cleaner.HideUser("Anna", true);
            cleaner.Clean("warm up: password token users @ ::");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var clean = "";
            for (var i = 0; i < 20; i++) clean = cleaner.Clean(line);
            Assert.IsTrue(clock.ElapsedMilliseconds < 5000, $"{clock.ElapsedMilliseconds} ms for 20 lines");
            Assert.IsTrue(clean.Length < 10000, $"{clean.Length} letters");
        }

        /// <summary>
        /// "Jebediah &lt;hidden&gt;" would tell everybody that the password is Kerman.
        /// </summary>
        [TestMethod]
        public void APasswordThatIsAWordIsNotGivenAwayByTakingItOut()
        {
            var cleaner = new ReportCleaner();
            cleaner.HidePassword("Kerman");
            cleaner.HidePassword("xK9!pqz");
            Assert.AreEqual("Jebediah Kerman says <hidden>", cleaner.Clean("Jebediah Kerman says xK9!pqz"));
        }

        [DataTestMethod]
        [DataRow("[16:08:29][Chat]: Anna: my secret plan", "[16:08:29][Chat]: <left out>")]
        [DataRow("[16:08:29][Chat]: ", "[16:08:29][Chat]: ")]
        [DataRow("[16:08:29][LMP]: Command input: hello all", "[16:08:29][LMP]: Command input: <left out>")]
        [DataRow("[16:08:29][LMP]: Command input: /say hello", "[16:08:29][LMP]: Command input: <left out>")]
        [DataRow("[16:08:29][LMP]: Broadcasting hello", "[16:08:29][LMP]: Broadcasting <left out>")]
        [DataRow("[16:08:29][LMP]: Command input: /listpoints", "[16:08:29][LMP]: Command input: /listpoints")]
        [DataRow("[16:08:29][LMP]: Client Anna joined [Chat]: x", "[16:08:29][LMP]: Client Anna joined [Chat]: x")]
        public void ChatIsLeftOutOnlyWhenSomebodyWantsThat(string line, string withoutChat)
        {
            Assert.AreEqual(line, new ReportCleaner().Clean(line));
            Assert.AreEqual(withoutChat, new ReportCleaner { LeaveOutChat = true }.Clean(line));
        }

        /// <summary>
        /// The report may go to a player of another agency.
        /// </summary>
        [TestMethod]
        public void WhatIsSaidInAnAgencyIsNeverInAReport() =>
            Assert.AreEqual("[16:08:29][Chat]: <left out>", new ReportCleaner().Clean("[16:08:29][Chat]: [Shared Base] Anna: my secret plan"));

        private class SomeSettings
        {
            public string ServerName { get; set; } = "Our server";
            public string Password { get; set; } = "abc";
            public string AddedNextYear { get; set; } = "https://secret";
            public string Empty { get; set; } = "";
            public bool Voice { get; set; } = true;
            public float Rate { get; set; } = 1.5f;
            public DayOfWeek Day { get; set; } = DayOfWeek.Monday;
            public List<string> Servers { get; set; } = new List<string> { "84.1.2.3" };
        }

        [TestMethod]
        public void ATextInTheSettingsIsOnlyShownWhenItIsKnownToBeHarmless()
        {
            CollectionAssert.AreEqual(new[]
            {
                "AddedNextYear: <hidden>", "Day: Monday", "Empty: <empty>", "Password: <hidden>", "Rate: 1.5",
                "ServerName: Our server", "Servers: <1 entries>", "Voice: true"
            }, SettingsText.Describe(new SomeSettings(), "ServerName").ToArray());
        }

        private static byte[] Bytes(int count) => Enumerable.Range(0, count).Select(i => (byte)(i * 7)).ToArray();

        [TestMethod]
        public void PartsArriveInPiecesAndWhoSendsNoneIsNotWaitedForForEver()
        {
            var inbox = new ReportInbox(new[] { "Anna", "Bob", "Carl", "Dora", ReportInbox.Server }, 100);
            var part = Bytes(ReportRules.PieceBytes * 2 + 1);
            var pieces = ReportInbox.Split(part).ToArray();
            Assert.AreEqual(3, pieces.Length);
            Assert.AreEqual(3, ReportInbox.PiecesOf(part));

            Assert.IsTrue(inbox.Take("Anna", 0, 3, pieces[0], 101));
            Assert.AreEqual(1 / 3.0, inbox.Progress("Anna"), 0.001);
            Assert.IsNull(inbox.PartOf("Anna"));
            Assert.IsTrue(inbox.Take("Anna", 1, 3, pieces[1], 102));
            Assert.IsTrue(inbox.Take("Anna", 2, 3, pieces[2], 103));
            CollectionAssert.AreEqual(part, inbox.PartOf("Anna"));
            Assert.IsFalse(inbox.Take("Anna", 0, 3, pieces[0], 104), "it is complete");
            Assert.IsFalse(inbox.Take("Eve", 0, 1, pieces[0], 104), "nobody asked her");

            Assert.IsTrue(inbox.End("Bob", ReportPartState.Declined));
            Assert.IsTrue(inbox.Take("Carl", 0, 2, pieces[0], 110));
            Assert.IsTrue(inbox.Take(ReportInbox.Server, 0, 1, pieces[0], 110));
            Assert.IsFalse(inbox.IsOver(129));
            Assert.IsFalse(inbox.IsOver(131), "Carl sent something 21 s ago");
            Assert.AreEqual(ReportPartState.Silent, inbox.StateOf("Dora"));
            Assert.AreEqual(ReportPartState.Coming, inbox.StateOf("Carl"));
            inbox.End("Carl", ReportPartState.Gone);
            Assert.IsTrue(inbox.IsOver(132));
            Assert.AreEqual(ReportPartState.Gone, inbox.StateOf("Carl"));
            Assert.AreEqual(ReportPartState.Declined, inbox.StateOf("Bob"));
        }

        [TestMethod]
        public void NobodyCanSendWithoutEnd()
        {
            var most = ReportRules.PartBytes / ReportRules.PieceBytes;
            ReportInbox Inbox() => new ReportInbox(new[] { "Eve" }, 0);
            void IsRefused(ReportInbox inbox, int number, int count, byte[] piece)
            {
                Assert.IsFalse(inbox.Take("Eve", number, count, piece, 1));
                Assert.AreEqual(ReportPartState.Silent, inbox.StateOf("Eve"));
            }

            IsRefused(Inbox(), 0, most + 1, Bytes(10));
            IsRefused(Inbox(), 0, 1, Bytes(ReportRules.PieceBytes + 1));
            IsRefused(Inbox(), 0, 1, Bytes(0));
            IsRefused(Inbox(), 1, 2, Bytes(10));
            IsRefused(Inbox(), 0, 0, Bytes(10));
            IsRefused(Inbox(), -1, 1, Bytes(10));
            var changesItsMind = Inbox();
            Assert.IsTrue(changesItsMind.Take("Eve", 0, 2, Bytes(10), 1));
            IsRefused(changesItsMind, 1, 3, Bytes(10));

            var slow = Inbox();
            for (var i = 0; i < 9; i++) Assert.IsTrue(slow.Take("Eve", i, most, Bytes(10), i * 20) && !slow.IsOver(i * 20));
            Assert.IsTrue(slow.IsOver(ReportRules.MostSeconds + 1), "one piece in 20 s does not hold a report open");
        }

        [TestMethod]
        public void NobodyCanMakeTheOthersSendAllEvening()
        {
            var limit = new ReportLimit();
            Assert.AreEqual(0, limit.SecondsToWait(5));
            limit.Begins(5);
            Assert.AreEqual(50, limit.SecondsToWait(15));
            for (var i = 1; i < ReportRules.ReportsPerHour; i++)
            {
                Assert.AreEqual(0, limit.SecondsToWait(5 + i * 100));
                limit.Begins(5 + i * 100);
            }

            Assert.AreEqual(2005, limit.SecondsToWait(1600), "the first one was at 5 s");
            Assert.AreEqual(0, limit.SecondsToWait(3605));
        }

        private string _folder;

        [TestInitialize]
        public void MakeFolder() => _folder = Directory.CreateTempSubdirectory("lmp-report-").FullName;

        [TestCleanup]
        public void RemoveFolder() => Directory.Delete(_folder, true);

        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

        /// <summary>
        /// The game still runs in the first folder. In the copy it is as if the computer had ended it.
        /// </summary>
        private void CopyToNextStart(string name)
        {
            var next = Path.Combine(_folder, name);
            Directory.CreateDirectory(next);
            foreach (var file in Directory.GetFiles(Path.Combine(_folder, "game"), "*.log")) File.Copy(file, Path.Combine(next, Path.GetFileName(file)));
            if (File.Exists(Path.Combine(_folder, "game", "session.open"))) File.WriteAllText(Path.Combine(next, "session.open"), "");
        }

        /// <summary>
        /// The game is ended by force: what the log had until then is still there after the next start, which begins a new one.
        /// </summary>
        [TestMethod]
        public void TheLogOfACrashedSessionIsKept()
        {
            var crashed = new SessionLog(Path.Combine(_folder, "game"));
            crashed.Start(new[] { "Kerbal Space Program - 1.12.5.3190" });
            Assert.IsFalse(crashed.LastEndedBadly, "there was none");
            Assert.IsNull(crashed.LastBegan);
            crashed.Write("LOG", "flying", "");
            crashed.Write("EXC", "NullReferenceException: x", "A.B ()\nC.D ()\n");
            crashed.Flush(Patience);
            CopyToNextStart("next");

            var next = new SessionLog(Path.Combine(_folder, "next"));
            next.Start(Array.Empty<string>());
            Assert.IsTrue(next.LastEndedBadly);
            Assert.IsTrue(Math.Abs((DateTimeOffset.Now - next.LastBegan.Value).TotalSeconds) < 30);
            var last = next.Read(true, ReportRules.LogBytes).ToArray();
            Assert.AreEqual("Kerbal Space Program - 1.12.5.3190", last[1]);
            StringAssert.Matches(last[2], new System.Text.RegularExpressions.Regex(@"^\[LOG \d\d:\d\d:\d\d\.\d\d\d\] flying$"));
            StringAssert.EndsWith(last[3], "] NullReferenceException: x");
            CollectionAssert.AreEqual(new[] { "\tA.B ()", "\tC.D ()" }, last.Skip(4).ToArray());
            Assert.AreEqual(1, next.Read(false, ReportRules.LogBytes).Count(), "only its title");
        }

        [TestMethod]
        public void ASessionThatEndedWellIsNoCrash()
        {
            var game = new SessionLog(Path.Combine(_folder, "game"));
            game.Start(Array.Empty<string>());
            game.EndsWell();
            CopyToNextStart("next");
            var next = new SessionLog(Path.Combine(_folder, "next"));
            next.Start(Array.Empty<string>());
            Assert.IsFalse(next.LastEndedBadly);
            Assert.IsNotNull(next.LastBegan);
        }

        /// <summary>
        /// Somebody starts KSP twice by mistake. It must not take the log of the first one away.
        /// </summary>
        [TestMethod]
        public void ASecondGameFromTheSameFolderLeavesTheLogAlone()
        {
            var folder = Path.Combine(_folder, "game");
            var game = new SessionLog(folder);
            game.Start(new[] { "the first game" });
            Assert.ThrowsException<IOException>(() => new SessionLog(folder).Start(new[] { "the second game" }));
            game.Write("LOG", "still here", "");
            game.Flush(Patience);
            var log = game.Read(false, ReportRules.LogBytes).ToArray();
            Assert.AreEqual("the first game", log[1]);
            StringAssert.EndsWith(log[2], "still here");
            game.EndsWell();
            game.EndsWell();
            var next = new SessionLog(folder);
            Assert.ThrowsException<InvalidOperationException>(() => next.Start(Broken()));
            next = new SessionLog(folder);
            next.Start(Array.Empty<string>());
            Assert.IsFalse(next.LastEndedBadly, "neither the second game nor the failed start is a crash");
        }

        private static IEnumerable<string> Broken()
        {
            yield return "one line";
            throw new InvalidOperationException("x");
        }

        [TestMethod]
        public void AFileThatCannotBeReadSaysSoAndTheOthersAreThere()
        {
            CollectionAssert.AreEqual(new[] { "one line", "----- could not be read: InvalidOperationException: x -----" }, ReportLines.Clean(Broken, line => line).ToArray());
            CollectionAssert.AreEqual(new[] { "a", "b" }, ReportLines.Clean(() => new[] { "a", "b" }, line => line).ToArray());
        }

        /// <summary>
        /// The exception names the whole path of the file.
        /// </summary>
        [TestMethod]
        public void WhyAFileCannotBeReadIsCleanedToo()
        {
            var folder = Path.Combine(_folder, "home", "annahansen");
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "LMPModControl.xml");
            using var held = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
            var line = ReportLines.Clean(() => LogEnd.Read(path, 1000), new ReportCleaner().Clean).Single();
            StringAssert.StartsWith(line, "----- could not be read: IOException: ");
            StringAssert.Contains(line, Path.Combine("<user>", "LMPModControl.xml"));
            Assert.IsFalse(line.Contains("annahansen"), line);
        }

        /// <summary>
        /// A mod that writes the same error in every frame for a whole evening
        /// </summary>
        [TestMethod]
        public void TheLogNeverFillsTheDiskAndKeepsItsBeginningAndItsEnd()
        {
            const int lines = 40000;
            var folder = Path.Combine(_folder, "game");
            var game = new SessionLog(folder, 10000, 50000);
            game.Start(new[] { "the beginning" });
            for (var i = 0; i < lines; i++) game.Write("ERR", $"error number {i}", "");
            game.Flush(Patience);

            Assert.IsTrue(new DirectoryInfo(folder).GetFiles().Sum(f => f.Length) < 10000 + 2 * 50000 + 20000);
            var log = game.Read(false, 60000).ToArray();
            Assert.AreEqual("the beginning", log[1]);
            StringAssert.EndsWith(log[2], "error number 0");
            StringAssert.EndsWith(log[^1], $"error number {lines - 1}");
            var numbers = log.Where(l => l.Contains("error number")).Select(l => int.Parse(l.Substring(l.LastIndexOf(' ')))).ToArray();
            Assert.AreEqual(1, numbers.Zip(numbers.Skip(1)).Count(pair => pair.Second != pair.First + 1), "one gap, between the beginning and the end");
            Assert.IsTrue(numbers.Length > 1000 && log.Sum(l => l.Length + 1) < 10000 + 60000 + 1000);
        }

        [TestMethod]
        public void TheEndOfALogThatIsBeingWritten()
        {
            var path = Path.Combine(_folder, "x.log");
            using var writer = new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read));
            for (var i = 0; i < 1000; i++) writer.WriteLine($"line {i}");
            writer.Flush();
            var end = LogEnd.Read(path, 100).ToArray();
            StringAssert.Contains(end[0], "left out here");
            Assert.AreEqual("line 999", end[^1]);
            Assert.IsTrue(end.Skip(1).All(l => l.StartsWith("line 9")) && end.Length > 5);
            Assert.AreEqual(1000, LogEnd.Read(path, 1 << 20).Count());
            Assert.AreEqual(0, LogEnd.Read(path + "x", 100).Count());
        }
    }
}
