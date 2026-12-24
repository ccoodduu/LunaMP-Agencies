using LmpCommon.Enums;
using LmpCommon.Hosting;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace LmpCommonTest
{
    [TestClass]
    public class ServerFolderTest
    {
        private string _path;
        private ServerFolder _folder;

        [TestInitialize]
        public void Create()
        {
            _path = Path.Combine(Path.GetTempPath(), "LmpServerFolder " + Guid.NewGuid());
            Directory.CreateDirectory(_path);
            _folder = new ServerFolder(_path);
        }

        [TestCleanup]
        public void Delete() => Directory.Delete(_path, true);

        [TestMethod]
        public void ANewFolderGetsNameAndPasswordAndIsNotInThePublicList()
        {
            Assert.IsTrue(_folder.IsNew);
            Assert.AreEqual("", _folder.Password);
            _folder.Prepare("Jeb & Bill's <server>", "a<b&\"c\"", TerrainQuality.Low);
            Assert.IsFalse(_folder.IsNew);
            Assert.AreEqual("a<b&\"c\"", _folder.Password);
            StringAssert.Contains(File.ReadAllText(Path.Combine(_path, "Config", "GeneralSettings.xml")), "Jeb &amp; Bill's &lt;server&gt;");
            StringAssert.Contains(File.ReadAllText(Path.Combine(_path, "Config", "GeneralSettings.xml")), "<TerrainQuality>Low<");
            StringAssert.Contains(File.ReadAllText(Path.Combine(_path, "Config", "MasterServerSettings.xml")), "<RegisterWithMasterServer>false<");
        }

        [TestMethod]
        public void TheBuildOfTheServerIsKnownBeforeItStarts()
        {
            Assert.AreEqual(0, _folder.Build);
            var file = Path.Combine(Directory.CreateDirectory(Path.Combine(_path, "Updater")).FullName, "build.txt");
            File.WriteAllText(file, "101");
            Assert.AreEqual(101, _folder.Build);
            File.WriteAllText(file, "nonsense");
            Assert.AreEqual(0, _folder.Build);
        }

        [TestMethod]
        public void AStartingServerIsNotTakenForTheOneBefore()
        {
            _folder.TryTake(out var before);
            _folder.TryTell(new RunningServer { Start = "first", Port = 8800, Ready = true });
            before.Dispose();

            _folder.TryTake(out var held);
            using (held) Assert.IsFalse(_folder.Find().Ready);
        }

        [TestMethod]
        public void WhatIsThereIsNeverWrittenOver()
        {
            Directory.CreateDirectory(Path.Combine(_path, "Config"));
            var master = Path.Combine(_path, "Config", "MasterServerSettings.xml");
            File.WriteAllText(master, "mine");
            _folder.Prepare("one", "first", TerrainQuality.High);
            Assert.AreEqual("mine", File.ReadAllText(master));
            _folder.Prepare("two", "second", TerrainQuality.High);
            Assert.AreEqual("first", _folder.Password);

            var other = new ServerFolder(Path.Combine(_path, "other"));
            Directory.CreateDirectory(Path.Combine(other.Location, "Universe"));
            Assert.IsFalse(other.IsNew);
            other.Prepare("three", "third", TerrainQuality.High);
            Assert.IsFalse(Directory.Exists(Path.Combine(other.Location, "Config")));
        }

        [TestMethod]
        public void AfterAStartInVainTheFolderIsNewAgain()
        {
            Directory.CreateDirectory(Path.Combine(_path, "Config"));
            var mine = Path.Combine(_path, "Config", "MasterServerSettings.xml");
            File.WriteAllText(mine, "mine");
            ServerFolder.TakeBack(_folder.Prepare("one", "first", TerrainQuality.High));
            Assert.IsTrue(_folder.IsNew);
            Assert.AreEqual("mine", File.ReadAllText(mine), "only what this start wrote is taken back");
            File.Delete(mine);

            // The second file cannot be written, as on a full disk.
            var blocked = Path.Combine(_path, "Config", "GeneralSettings.xml.part");
            Directory.CreateDirectory(blocked);
            Assert.ThrowsException<UnauthorizedAccessException>(() => _folder.Prepare("two", "second", TerrainQuality.High));
            Assert.IsTrue(_folder.IsNew);
            Assert.IsFalse(File.Exists(mine));
            Directory.Delete(blocked);
            Assert.AreEqual(2, _folder.Prepare("three", "third", TerrainQuality.High).Count);
            Assert.AreEqual(2, Directory.GetFiles(Path.Combine(_path, "Config")).Length);
        }

        [TestMethod]
        public void OnlyOneServerCanTakeTheFolderAndItIsFoundWhileItRuns()
        {
            Assert.IsNull(_folder.Find());
            Assert.IsTrue(_folder.TryTake(out var held));
            using (held)
            {
                Assert.IsFalse(new ServerFolder(_path).TryTake(out _));
                Assert.IsFalse(_folder.Find().Ready, "it has not said anything yet");

                _folder.TryTell(new RunningServer { Game = @"C:\Games=1\KSP", Start = "abc", Port = 8801, Ready = true });
                _folder.TryTell(new RunningServer { Game = @"C:\Games=2\KSP", Start = "abc", Port = 8802, Ready = true });
                var server = _folder.Find();
                Assert.AreEqual((@"C:\Games=2\KSP", "abc", 8802, true), (server.Game, server.Start, server.Port, server.Ready));
            }

            Assert.IsNull(_folder.Find(), "what a server left behind that is gone does not count");
        }

        [TestMethod]
        public void AFolderThatCannotBeWrittenToIsNotTakenForAnotherServer()
        {
            File.WriteAllText(Path.Combine(_path, "Running"), "a file, so nothing can be written into it");
            Exception refused = null;
            try
            {
                _folder.TryTake(out _);
            }
            catch (Exception e)
            {
                refused = e;
            }

            Assert.IsTrue(refused is IOException || refused is UnauthorizedAccessException, $"{refused}");
            Assert.IsNull(_folder.Find());
        }

        [TestMethod, Timeout(30000)]
        public void TheGameReadsWhileTheServerWrites()
        {
            _folder.TryTake(out var held);
            using (held)
            using (var stop = new CancellationTokenSource())
            {
                var reader = Task.Run(() =>
                {
                    while (!stop.IsCancellationRequested)
                        if (_folder.Find() is { Ready: true } server) Assert.AreEqual(("a game", "abc", 8800), (server.Game, server.Start, server.Port));
                });
                for (var i = 0; i < 2000; i++)
                    Assert.IsTrue(_folder.TryTell(new RunningServer { Game = "a game", Start = "abc", Port = 8800, Ready = i % 2 == 0 }));
                stop.Cancel();
                reader.GetAwaiter().GetResult();
            }
        }

        [TestMethod]
        public void ARequestToStopIsForOneStartOnly()
        {
            _folder.TryTake(out var held);
            using (held)
            {
                _folder.AskToStop("old");
                _folder.AskToStop("new");
                _folder.RemoveOldRequests("new");
                Assert.IsTrue(_folder.IsAskedToStop("new"));
                Assert.IsFalse(_folder.IsAskedToStop("old"));
                Assert.IsFalse(_folder.IsAskedToStop(""));
                _folder.RemoveOldRequests("");
                Assert.IsFalse(_folder.IsAskedToStop("new"));
            }
        }

        [TestMethod]
        public void TheLastFatalErrorOfTheNewestLogIsShownWithoutItsDetails()
        {
            Assert.AreEqual(0, _folder.FatalLines(3, DateTime.MinValue).Count);
            var logs = Directory.CreateDirectory(Path.Combine(_path, "logs")).FullName;
            File.WriteAllText(Path.Combine(logs, "lmpserver_1.log"), "[12:00:00][Fatal]: old");
            File.SetLastWriteTimeUtc(Path.Combine(logs, "lmpserver_1.log"), DateTime.UtcNow.AddMinutes(-5));
            Assert.AreEqual(0, _folder.FatalLines(3, DateTime.UtcNow.AddMinutes(-1)).Count);

            using (var writer = new StreamWriter(new FileStream(Path.Combine(logs, "lmpserver_2.log"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite)))
            {
                writer.WriteLine("[12:00:00][LMP]: Starting");
                writer.Flush();
                Assert.AreEqual(0, _folder.FatalLines(3, DateTime.UtcNow.AddMinutes(-1)).Count, "it ended without an error");
                foreach (var line in new[] { "[12:00:01][Fatal]: first", "[12:00:02][Fatal]: No space", "   at one", "   at two", "   at three" }) writer.WriteLine(line);
                writer.Flush();
                CollectionAssert.AreEqual(new[] { "[12:00:02][Fatal]: No space", "   at one", "   at two" }, _folder.FatalLines(3, DateTime.UtcNow.AddMinutes(-1)));
            }
        }
    }
}
