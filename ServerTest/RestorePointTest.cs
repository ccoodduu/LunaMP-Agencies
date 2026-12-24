using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.RestorePoints;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ServerTest
{
    /// <summary>
    /// The names of restore points, which ones are thinned out, the zip, and what happens when going back is interrupted.
    /// </summary>
    [TestClass]
    public class RestorePointTest
    {
        private static readonly DateTime Now = new DateTime(2026, 12, 23, 20, 5, 0);
        private readonly string _root = Path.Combine(Path.GetTempPath(), "LMPRestorePoint_" + Guid.NewGuid().ToString("N"));
        private string Universe => Path.Combine(_root, "Universe");
        private string Zip => Path.Combine(_root, "point.zip");

        [TestInitialize]
        public void MakeUniverse() => Fill(("StartTime.txt", "start"), ("Vessels/a.txt", new string('a', 5000)), ("Agencies/.kerbals-migrated", "yes"));

        [TestCleanup]
        public void Clean() => Directory.Delete(_root, true);

        private static RestorePoint Point(DateTime time, string reason = RestorePoint.Auto, string name = null) =>
            RestorePoint.FromFile(RestorePoint.FileName(time, reason, name), DateTime.MinValue);

        [TestMethod]
        public void TheFileNameHoldsEverything()
        {
            var made = Point(Now);
            Assert.AreEqual("2026-12-23 20-05-00 (auto).zip", made.File);
            Assert.AreEqual((Now, "auto", (string)null), (made.Time, made.Reason, made.Name));

            var named = Point(Now, null, "før Månen");
            Assert.AreEqual("2026-12-23 20-05-00 før Månen.zip", named.File);
            Assert.AreEqual((Now, (string)null, "før Månen"), (named.Time, named.Reason, named.Name));

            foreach (var foreign in new[] { "from a friend.zip", "2026-13-45 20-05-00 (auto).zip" })
            {
                var other = RestorePoint.FromFile(foreign, Now);
                Assert.AreEqual((Now, (string)null, Path.GetFileNameWithoutExtension(foreign)), (other.Time, other.Reason, other.Name));
            }
        }

        [DataTestMethod]
        [DataRow("before the Mun", "before the Mun")]
        [DataRow("  a/b\\c:d*?\"<>|  ", "a b c d")]
        [DataRow("(auto)", "auto")]
        [DataRow("../../evil", "evil")]
        [DataRow("3", "")]
        [DataRow("...", "")]
        [DataRow(null, "")]
        public void ANameIsSafeForAFile(string typed, string expected) => Assert.AreEqual(expected, RestorePoint.CleanName(typed));

        [TestMethod]
        public void PointsAreFoundByNumberAndName()
        {
            var list = new[] { Point(Now), Point(Now.AddHours(-1), null, "Mun"), Point(Now.AddHours(-2), null, "mun"), Point(Now.AddHours(-3)) };
            Assert.AreSame(list[0], RestorePoint.Find(list, "1"));
            Assert.AreSame(list[3], RestorePoint.Find(list, " 4 "));
            Assert.AreSame(list[1], RestorePoint.Find(list, "MUN"), "the newer one of two with the same name");
            Assert.AreSame(list[2], RestorePoint.Find(list, "\"2026-12-23 18-05-00 mun.zip\""));
            Assert.AreSame(list[3], RestorePoint.Find(list, "2026-12-23 17-05-00 (auto)"));
            foreach (var nothing in new[] { "0", "5", "-1", "", null, "Minmus", "(auto)" }) Assert.IsNull(RestorePoint.Find(list, nothing), nothing);
        }

        [TestMethod]
        public void OldPointsAreThinnedOut()
        {
            var points = Enumerable.Range(0, 40 * 24 * 4).Select(i => Point(Now.AddMinutes(-15 * i))).ToList();
            var old = Point(Now.AddYears(-3), null, "the first landing");
            points.Add(old);
            var kept = points.Except(RestorePoint.Expired(points, Now)).ToArray();

            CollectionAssert.IsSubsetOf(points.Take(9).ToArray(), kept, "all of the last two hours");
            CollectionAssert.Contains(kept, old, "a name keeps a point");
            var hours = kept.Where(p => p != old && Now - p.Time > TimeSpan.FromHours(2) && Now - p.Time <= TimeSpan.FromDays(1)).ToArray();
            Assert.AreEqual(22, hours.Length);
            Assert.IsTrue(hours.All(p => p.Time.Minute == 50), "the last one of each hour");
            var days = kept.Where(p => p != old && Now - p.Time > TimeSpan.FromDays(1)).ToArray();
            Assert.AreEqual(29, days.Length);
            Assert.IsTrue(days.All(p => p.Time.Hour == 23 && p.Time.Minute == 50), "the last one of each day");
        }

        [TestMethod]
        public void OnlyTheLastFiveQuicksavesStay()
        {
            var quick = Enumerable.Range(0, 8).Select(i => Point(Now.AddDays(-i), RestorePoint.Quicksave + "Anna")).ToArray();
            var auto = Point(Now.AddDays(-7).AddHours(-3));
            Assert.IsTrue(quick.All(p => p.IsQuicksave) && !auto.IsQuicksave);
            CollectionAssert.AreEquivalent(quick.Skip(5).ToArray(), RestorePoint.Expired(quick.Append(auto), Now).ToArray(),
                "and they do not count as the last point of a day");
        }

        [TestMethod]
        public void WhatWasThereBeforeGoingBackStaysForAWeek()
        {
            var auto = Point(Now.AddHours(-30).AddMinutes(-20));
            var left = Enumerable.Range(0, 10).Select(i => Point(Now.AddHours(-30).AddMinutes(-i), RestorePoint.BeforeGoingBack)).ToArray();
            Assert.AreEqual(0, RestorePoint.Expired(left.Append(auto), Now).Count(), "and they do not count as the last point of a day");
            CollectionAssert.AreEquivalent(left, RestorePoint.Expired(left.Append(auto), Now.AddDays(6)).ToArray());
        }

        [TestMethod]
        public void TheLastLaunchesOfEachPlayerStayForADay()
        {
            RestorePoint Launch(double hoursAgo, string player, string craft = "Kerbal X") => Point(Now.AddHours(-hoursAgo), RestorePoint.LaunchOf(craft, player));
            var auto = Point(Now.AddHours(-30));
            var points = new[]
            {
                Launch(0, "Anna"), Launch(0.1, "Anna"), Launch(0.2, "Anna"), Launch(0.3, "Anna", "Big by Bob"), Launch(3, "Bob"), Launch(4, "Bob"), Launch(29, "Cilla"), auto
            };
            Assert.AreEqual(("(launch of Big by Bob by Anna)", "Anna", true, false), (points[3].Label, points[3].Player, points[3].IsLaunch, points[3].IsQuicksave));
            CollectionAssert.AreEquivalent(new[] { points[3], points[6] }, RestorePoint.Expired(points, Now).ToArray(), "and they do not count as the last point of a day");
            Assert.AreEqual("(launch of a craft by Anna)", Launch(0, "Anna", "???").Label);
        }

        [TestMethod]
        public void TheAgeOfAPointStartsAgainAfterGoingBack()
        {
            var (earlier, origin, made) = (Point(Now.AddMinutes(-60), RestorePoint.Start), Point(Now.AddMinutes(-40), RestorePoint.Start), Point(Now.AddMinutes(-2), RestorePoint.Start));
            double Minutes(RestorePoint point, RestorePoint from) => point.Age(Now, from, TimeSpan.FromMinutes(5)).TotalMinutes;
            Assert.AreEqual((60d, 40d), (Minutes(earlier, null), Minutes(origin, null)));
            Assert.AreEqual((25d, 5d, 2d), (Minutes(earlier, origin), Minutes(origin, origin), Minutes(made, origin)), "the 35 minutes after the second point never happened");
        }

        [TestMethod]
        public void WhatWasThereBeforeRevertingStaysForTwoHours()
        {
            var left = Enumerable.Range(0, 10).Select(i => Point(Now.AddMinutes(-20 * i - 5), RestorePoint.BeforeReverting)).ToArray();
            CollectionAssert.AreEquivalent(left.Skip(6).ToArray(), RestorePoint.Expired(left, Now).ToArray());
        }

        [TestMethod]
        public void PlayersWhoseWorkWouldBeLostAreKnown()
        {
            var point = new Dictionary<string, string> { ["Anna"] = "10:00", ["Bob"] = "09:00", ["Long Name"] = "08:00" };
            var read = LastPlayed.Parse(LastPlayed.Write(point));
            CollectionAssert.AreEquivalent(point, read.ToArray());
            Assert.AreEqual(0, LastPlayed.Since(point, read).Length);
            Assert.AreEqual(0, LastPlayed.Since(new Dictionary<string, string>(), read).Length);
            CollectionAssert.AreEqual(new[] { "Anna", "Cilla" }, LastPlayed.Since(new Dictionary<string, string>(point) { ["Anna"] = "11:00", ["Cilla"] = "11:00" }, read));
            CollectionAssert.AreEqual(new[] { "Bob" }, LastPlayed.Since(new Dictionary<string, string>(point) { ["Bob"] = "08:30" }, read), "in another past than that of the point");
            Assert.AreEqual(0, LastPlayed.Parse(null).Count);
        }

        [TestMethod]
        public void ThinningOutEveryQuarterOfAnHourKeepsTheSameAsThinningOutOnce()
        {
            var all = Enumerable.Range(0, 5 * 24 * 4).Select(i => Point(Now.AddMinutes(-15 * i))).Reverse().ToArray();
            var kept = new List<RestorePoint>();
            foreach (var point in all)
            {
                kept.Add(point);
                kept = kept.Except(RestorePoint.Expired(kept, point.Time)).ToList();
            }

            CollectionAssert.AreEqual(all.Except(RestorePoint.Expired(all, Now)).ToArray(), kept);
        }

        [TestMethod]
        public void TheZipBringsEverythingBackAndNoticesDamage()
        {
            Directory.CreateDirectory(Path.Combine(Universe, "Agencies/x/Kerbals"));
            Fill(("Screenshots/s.png", "picture"), ("Vessels/b.txt.123.tmp", "half"));
            Assert.IsTrue(Write());
            Assert.IsNull(UniverseArchive.Problem(Zip));
            Assert.IsTrue(UniverseArchive.IsSame(Zip, Universe));
            Assert.AreEqual((12345.678901234567, "Anna", 1), (UniverseArchive.ReadInfo(Zip).UniversalTime, UniverseArchive.ReadInfo(Zip).MadeBy, UniverseArchive.ReadInfo(Zip).Vessels));

            var target = Path.Combine(_root, "unpacked");
            UniverseArchive.Unpack(Zip, target);
            CollectionAssert.AreEquivalent(new[] { "Agencies", "Agencies/.kerbals-migrated", "Agencies/x", "Agencies/x/Kerbals", "RestorePoint.txt", "StartTime.txt", "Vessels", "Vessels/a.txt" },
                Directory.GetFileSystemEntries(target, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(target, p).Replace('\\', '/')).ToArray(),
                "an empty folder of kerbals means an agency without kerbals, pictures and unfinished files stay out");
            Assert.AreEqual(new string('a', 5000), File.ReadAllText(Path.Combine(target, "Vessels/a.txt")));

            Fill(("Vessels/a.txt", new string('a', 4999) + "b"));
            Assert.IsFalse(UniverseArchive.IsSame(Zip, Universe));

            var bytes = File.ReadAllBytes(Zip);
            for (var i = 0; i < bytes.Length; i += 7)
            {
                var damaged = (byte[])bytes.Clone();
                damaged[i] ^= 0xFF;
                File.WriteAllBytes(Zip, damaged);
                if (UniverseArchive.Problem(Zip) != null) continue;
                // Some bytes, like the time of a file, do not matter. What comes out must be the same.
                Directory.Delete(target, true);
                UniverseArchive.Unpack(Zip, target);
                Assert.AreEqual(new string('a', 5000), File.ReadAllText(Path.Combine(target, "Vessels/a.txt")), $"byte {i}");
            }

            File.WriteAllBytes(Zip, bytes.Take(bytes.Length / 2).ToArray());
            Assert.IsNotNull(UniverseArchive.Problem(Zip));
        }

        [TestMethod]
        public void AFileThatVanishesMakesTheZipIncomplete()
        {
            Assert.IsFalse(UniverseArchive.Write(Zip, Universe, new PointInfo(), file => file.EndsWith("a.txt") ? null : File.ReadAllBytes(file)));
        }

        [TestMethod]
        public void AZipCannotWriteOutsideOfTheUniverse()
        {
            using (var archive = System.IO.Compression.ZipFile.Open(Zip, System.IO.Compression.ZipArchiveMode.Create))
            {
                archive.CreateEntry("Universe/StartTime.txt");
                archive.CreateEntry("Universe/../../evil.txt");
            }

            StringAssert.Contains(UniverseArchive.Problem(Zip), "evil");
            Assert.ThrowsException<InvalidDataException>(() => UniverseArchive.Unpack(Zip, Path.Combine(_root, "unpacked")));
        }

        [TestMethod]
        public void GoingBackReplacesEverythingExceptPictures()
        {
            Assert.IsTrue(Write());
            Fill(("Vessels/new.txt", "new"), ("Screenshots/s.png", "picture"));
            File.Delete(Path.Combine(Universe, "Vessels/a.txt"));
            UniverseSwap.Run(Universe, folder => UniverseArchive.Unpack(Zip, folder));
            AssertUniverse("Agencies/.kerbals-migrated", "RestorePoint.txt", "Screenshots/s.png", "StartTime.txt", "Vessels/a.txt");
        }

        [TestMethod]
        public void NothingChangesWhenTheZipCannotBeUnpacked()
        {
            Assert.ThrowsException<IOException>(() => UniverseSwap.Run(Universe, folder =>
            {
                File.WriteAllText(Path.Combine(folder, "StartTime.txt"), "half");
                throw new IOException("disk full");
            }));
            Assert.IsFalse(UniverseSwap.IsHalfDone(Universe));
            AssertUniverse("Agencies/.kerbals-migrated", "StartTime.txt", "Vessels/a.txt");
            Assert.AreEqual("start", File.ReadAllText(Path.Combine(Universe, "StartTime.txt")));
        }

        /// <summary>Windows locks files, Linux does not, so this is about the rule and not about a real lock.</summary>
        [TestMethod]
        public void AFileThatIsLockedForAMomentIsTriedAgain()
        {
            var tries = 0;
            void Locked(int times)
            {
                if (++tries <= times) throw tries % 2 == 0 ? new IOException("in use") : new UnauthorizedAccessException("in use");
            }

            UniverseSwap.Patiently(() => Locked(3));
            Assert.AreEqual(4, tries);
            Assert.ThrowsException<UnauthorizedAccessException>(() => UniverseSwap.Patiently(() => throw new UnauthorizedAccessException("for ever"), TimeSpan.FromSeconds(0.3)));
            tries = 0;
            Assert.ThrowsException<InvalidDataException>(() => UniverseSwap.Patiently(() => { tries++; throw new InvalidDataException("damaged"); }));
            Assert.AreEqual(1, tries);
        }

        /// <summary>The server can be killed between any two steps. The next start finds one of these folders.</summary>
        [DataTestMethod]
        [DataRow("unpacking|", "StartTime.txt Vessels/a.txt", "old", DisplayName = "the zip was half unpacked")]
        [DataRow("complete|leaving", "StartTime.txt Vessels/a.txt", "new", DisplayName = "nothing has moved")]
        [DataRow("complete|leaving/Vessels/a.txt", "StartTime.txt", "new", DisplayName = "half of the old universe is out")]
        [DataRow("arriving|leaving/StartTime.txt leaving/Vessels/a.txt", "", "new", DisplayName = "the old universe is out")]
        [DataRow("arriving/Vessels/new.txt|leaving/StartTime.txt leaving/Vessels/a.txt", "StartTime.txt=new", "new", DisplayName = "half of the new universe is in")]
        [DataRow("arriving/|leaving/Vessels/a.txt", "StartTime.txt=new Vessels/new.txt", "new", DisplayName = "the old universe is half deleted")]
        [DataRow("refused|leaving/Vessels/a.txt", "StartTime.txt", "old", DisplayName = "the old universe is half back")]
        public void AnInterruptedSwapIsFinished(string places, string inUniverse, string result)
        {
            Directory.Delete(Universe, true);
            string arriving = places.Split('|')[0], leaving = places.Split('|')[1];
            Fill(arriving.Contains('/') ? new[] { arriving } : new[] { arriving + "/StartTime.txt", arriving + "/Vessels/new.txt" }, "new", UniverseSwap.Folder + "/");
            Fill(leaving.Split(' '), "old", UniverseSwap.Folder + "/");
            foreach (var file in inUniverse.Split(' ')) Fill(new[] { file.Split('=')[0] }, file.Contains('=') ? "new" : "old", "");

            UniverseSwap.Finish(Universe);

            AssertUniverse("StartTime.txt", result == "new" ? "Vessels/new.txt" : "Vessels/a.txt");
            Assert.AreEqual(result, File.ReadAllText(Path.Combine(Universe, "StartTime.txt")));
        }

        [TestMethod]
        public void TheInfoRemembersTheLaunchAndWhereThePlayersWere()
        {
            var place = new LmpCommon.Quicksave.PlayerPlace { Scene = LmpCommon.Quicksave.PlaceScene.Flight, VesselId = Guid.NewGuid(), Kerbal = "Bob Kerman", Flies = true };
            var info = PointInfo.Parse(new PointInfo { Launch = 7, Places = new Dictionary<string, LmpCommon.Quicksave.PlayerPlace> { ["Anna-1"] = place } }.ToString());
            Assert.AreEqual(("Anna-1", place.ToString(), 7), (info.Places.Single().Key, info.Places.Single().Value.ToString(), info.Launch));
        }

        private bool Write() => UniverseArchive.Write(Zip, Universe, new PointInfo { UniversalTime = 12345.678901234567, MadeBy = "Anna", Vessels = 1 }, File.ReadAllBytes);

        private void AssertUniverse(params string[] files) => CollectionAssert.AreEquivalent(files,
            Directory.GetFiles(Universe, "*", SearchOption.AllDirectories).Select(p => Path.GetRelativePath(Universe, p).Replace('\\', '/')).ToArray());

        private void Fill(params (string Name, string Text)[] files)
        {
            foreach (var (name, text) in files) Fill(new[] { name }, text, "");
        }

        /// <summary>A name that ends with a slash is an empty folder.</summary>
        private void Fill(IEnumerable<string> names, string text, string folder)
        {
            foreach (var name in names.Where(n => n != ""))
            {
                var path = Path.Combine(Universe, folder + name);
                Directory.CreateDirectory(name.EndsWith("/") || !name.Contains('.') ? path : Path.GetDirectoryName(path)!);
                if (name.Contains('.')) File.WriteAllText(path, text, new UTF8Encoding(false));
            }
        }
    }
}
