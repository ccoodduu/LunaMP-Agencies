using System;
using System.Collections.Generic;
using System.Linq;
using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class PlaybackClockTest
    {
        private const double Frame = 0.02;

        /// <summary>
        /// Two games and the way between them. Sending every 50 ms like the client does; the receiver takes steps of a physics frame.
        /// </summary>
        private sealed class Flight
        {
            public double Seconds = 60, Interval = 0.05, Ping = 0.02, Jitter, Lost;
            /// <summary>Seconds between the messages of a second craft of the same player, and when it exists. 0 for none.</summary>
            public double SecondInterval, SecondFrom, SecondUntil = double.MaxValue;
            /// <summary>Game time of the sender at a real time.</summary>
            public Func<double, double> Sender = t => 1000 + t;
            /// <summary>How fast the players let the time run at a real time. All games do that at the same moment.</summary>
            public Func<double, double> Rate = _ => 1;
            /// <summary>Whether the game of the receiver runs at a real time.</summary>
            public Func<double, bool> Runs = _ => true;

            /// <summary>When a message of the second craft arrived, and its game time.</summary>
            public readonly List<(double At, double GameTime)> SecondShown = new List<(double, double)>();

            /// <summary>Real time, how late the shown moment is, how far it moved, and whether a newer message was there to move to.</summary>
            public List<(double At, double Late, double Step, bool HasNext)> Play()
            {
                var random = new Random(1);
                var clock = new PlaybackClock();
                var underWay = new List<(double Arrives, double GameTime)>();
                var shown = new List<(double, double, double, bool)>();
                double rate = 1, last = double.NaN, newest = 0, nextSend = 0, nextSecond = 0;
                Guid first = Guid.NewGuid(), second = Guid.NewGuid();
                for (var t = 0.0; t < Seconds; t += Frame)
                {
                    if (t >= nextSend)
                    {
                        nextSend += Interval;
                        if (random.NextDouble() >= Lost) underWay.Add((t + Ping + random.NextDouble() * Jitter, Sender(t)));
                    }

                    if (SecondInterval > 0 && t >= nextSecond && t >= SecondFrom && t < SecondUntil)
                    {
                        nextSecond = t + SecondInterval;
                        clock.Received(second, Sender(t - Ping), t);
                        SecondShown.Add((t, Sender(t - Ping)));
                    }

                    foreach (var message in underWay.Where(m => m.Arrives <= t).ToList())
                    {
                        underWay.Remove(message);
                        if (message.GameTime <= newest) continue; // UnreliableSequenced drops it
                        newest = message.GameTime;
                        clock.Received(first, message.GameTime, t);
                    }

                    if (!Runs(t)) continue;
                    if (Rate(t) != rate) clock.RateChanged(Rate(t) / rate);
                    rate = Rate(t);
                    var now = clock.Advance(t);
                    if (double.IsNaN(now)) continue;
                    shown.Add((t, Sender(t) - now, now - last, now <= newest));
                    last = now;
                }

                return shown.Where(s => s.Item1 > 3).ToList();
            }
        }

        private static void IsSmooth(IEnumerable<(double At, double Late, double Step, bool HasNext)> shown, double hasNext = 0.99)
        {
            var frames = shown.ToList();
            Assert.IsTrue(frames.All(f => f.Step >= Frame * 0.6 && f.Step <= Frame * 1.6),
                $"the speed changes too much, a frame shows {frames.Min(f => f.Step)} to {frames.Max(f => f.Step)} s");
            Assert.IsTrue(frames.Count(f => f.HasNext) >= frames.Count * hasNext, $"stands still, only {frames.Count(f => f.HasNext)} of {frames.Count} frames have a next message");
        }

        [TestMethod]
        public void ShowsTheOthersSmoothlyAndHardlyLate()
        {
            var shown = new Flight().Play();
            IsSmooth(shown);
            Assert.IsTrue(shown.Max(s => s.Late) < 0.25, $"{shown.Max(s => s.Late)} s late");
        }

        [TestMethod]
        public void WaitsLongerOnABadConnection()
        {
            var shown = new Flight { Ping = 0.04, Jitter = 0.06, Lost = 0.02 }.Play();
            IsSmooth(shown, 0.97);
            Assert.IsTrue(shown.Max(s => s.Late) < 0.4, $"{shown.Max(s => s.Late)} s late");
        }

        /// <summary>
        /// The clock of a slow game falls behind until LMP sets it, 3.5 s at once. Nobody else may notice more than a moment of it.
        /// </summary>
        [TestMethod]
        public void DoesNotCareAboutTheClockOfTheSender()
        {
            var shown = new Flight { Sender = t => 1000 + t - t * 0.05 % 3.5 }.Play();
            IsSmooth(shown.Where(s => Math.Abs(s.Step) < 1));
            Assert.IsTrue(shown.Count(s => s.Step > 1) <= 1, "jumps more often than the clock");
            Assert.IsTrue(shown.OrderBy(s => s.Late).ElementAt(shown.Count * 98 / 100).Late < 0.3);
        }

        /// <summary>
        /// While LMP sets the clock of a slow game the player flies on, so nobody may see a craft wait or jump. Everything else that happened
        /// is sent with the game time, which has to fit to the place.
        /// </summary>
        [TestMethod]
        public void ShowsNothingOfTheTimeThatAnotherGameSkips()
        {
            const double speed = 0.65;
            double GameTime(double t) => 1000 + t * speed + Math.Floor(t * (1 - speed) / 3.5) * 3.5;
            var clock = new PlaybackClock();
            var crafts = new[] { (Id: Guid.NewGuid(), Every: 4), (Id: Guid.NewGuid(), Every: 9) };
            var way = new List<(double Progress, double At)>[] { new List<(double, double)>(), new List<(double, double)>() };
            var before = new double[2];
            for (var i = 0; i < 3000; i++)
            {
                var now = i * Frame;
                for (var c = 0; c < 2; c++) if (i % crafts[c].Every == 0) way[c].Add((clock.Received(crafts[c].Id, GameTime(now), now + 0.03), now));
                var shown = clock.Advance(now + 0.035);
                if (i < 250) continue;

                var places = way.Select(w =>
                {
                    var next = w.FindIndex(m => m.Progress > clock.Progress);
                    Assert.IsTrue(next > 0, $"no next message at {now} s");
                    var (from, to) = (w[next - 1], w[next]);
                    return from.At + (to.At - from.At) * (clock.Progress - from.Progress) / (to.Progress - from.Progress);
                }).ToArray();
                Assert.AreEqual(places[0], places[1], 0.001, $"the two are not at the same moment at {now} s");
                if (i > 250) Assert.AreEqual(Frame, places[0] - before[0], Frame * 0.5, $"waits or jumps at {now} s");
                Assert.IsTrue(Math.Abs(GameTime(places[0]) - shown) < 0.01 || Math.Abs(GameTime(places[0]) - shown) is > 3.49 and < 3.51 && GameTime(places[0] - 0.2) != GameTime(places[0]) - 0.2 * speed,
                    $"shows {shown} for {GameTime(places[0])} at {now} s");
                before = places;
            }
        }

        /// <summary>
        /// The players let the time in the air run 4 times faster for a while. Then a craft must not fall behind and jump again and again.
        /// </summary>
        [DataTestMethod]
        [DataRow(0.05, 0.02)]
        [DataRow(0.15, 0.02)]
        [DataRow(0.15, 0.2)]
        public void KeepsUpWithFasterTime(double interval, double ping)
        {
            double Rate(double t) => t > 20 && t < 40 ? 4 : 1;
            var shown = new Flight { Interval = interval, Ping = ping, Rate = Rate, Sender = t => 1000 + t + 3 * Math.Max(0, Math.Min(20, t - 20)) }.Play();
            Assert.IsTrue(shown.All(s => s.Step > 0 && s.Step < 0.3), "goes back or jumps");
            foreach (var frame in shown.Where(s => s.At < 20 || s.At > 21 && s.At < 40 || s.At > 41))
                Assert.AreEqual(Rate(frame.At), frame.Step / Frame, Rate(frame.At) * 0.5, $"jumps or waits at {frame.At} s");
            Assert.IsTrue(shown.Where(s => s.At < 20 || s.At > 25 && s.At < 40 || s.At > 45).All(s => s.HasNext && s.Late / Rate(s.At) < 0.4 + ping));
        }

        /// <summary>
        /// At the end of a warp a game may hear too late that it is over. Its time goes much too far and then back again. The time that it
        /// skipped before must not come back later.
        /// </summary>
        [TestMethod]
        public void ShowsTheRightTimeAfterAWarpThatWentTooFar()
        {
            double GameTime(double t) => 1000 + (t < 20 ? t : t < 25.5 ? 20 + (t - 20) * 100 : 520 + (t - 25));
            var clock = new PlaybackClock();
            var crafts = new[] { (Id: Guid.NewGuid(), Every: 3), (Id: Guid.NewGuid(), Every: 8) };
            for (var i = 0; i < 4000; i++)
            {
                var now = i * Frame;
                foreach (var craft in crafts) if (i % craft.Every == 0) clock.Received(craft.Id, GameTime(now), now + 0.03);
                var shown = clock.Advance(now + 0.035);
                if (now > 28) Assert.AreEqual(GameTime(now), shown, 1, $"at {now} s");
            }
        }

        /// <summary>
        /// While a game loads, the messages pile up. Playing all of them would show the others late for as long as the game stood still.
        /// </summary>
        [TestMethod]
        public void SkipsWhatItMissedAfterAFreeze()
        {
            var shown = new Flight { Runs = t => t < 20 || t > 28 }.Play();
            Assert.IsTrue(shown.Where(s => s.At > 28.1).Max(s => s.Late) < 0.3);
            Assert.AreEqual(1, shown.Count(s => s.Step > 1));
        }

        /// <summary>
        /// A paused game sends the same time as before the pause, so everything that comes now seems very late.
        /// </summary>
        [TestMethod]
        public void GoesOnAfterThePauseOfAnotherPlayer()
        {
            var shown = new Flight { Sender = t => 1000 + (t < 20 ? t : t < 30 ? 20 : t - 10) }.Play();
            IsSmooth(shown.Where(s => s.At > 31));
            Assert.IsTrue(shown.Where(s => s.At > 31).Max(s => s.Late) < 0.3);
        }

        [TestMethod]
        public void KeepsMoreDistanceToASlowSender()
        {
            var shown = new Flight { Interval = 0.15 }.Play();
            IsSmooth(shown);
            Assert.IsTrue(shown.Max(s => s.Late) < 0.6, $"{shown.Max(s => s.Late)} s late");
        }

        /// <summary>
        /// A computer that is too slow for KSP makes only half of the physics frames.
        /// </summary>
        [TestMethod]
        public void IsNotLateOnASlowComputer()
        {
            var frame = 0;
            var shown = new Flight { Runs = _ => ++frame % 10 < 4 }.Play().Where(s => s.At > 10).ToList();
            Assert.IsTrue(shown.Max(s => s.Late) < 0.35, $"{shown.Max(s => s.Late)} s late");
            Assert.IsTrue(shown.All(s => s.Step > 0 && s.Step < 0.1), "jumps");
        }

        /// <summary>
        /// A game that loads something falls to less than half its speed at once. LMP makes up for it afterwards at 1.2 times the speed.
        /// </summary>
        [TestMethod]
        public void IsHardlyLaterWhenTheGamesChangeTheirSpeed()
        {
            double Slows(double t, double from) => 1000 + t - 0.55 * Math.Max(0, Math.Min(3, t - from)) + 0.2 * Math.Max(0, Math.Min(8.25, t - from - 3));
            var frame = 0;
            var shown = new Flight { Ping = 0.1, Sender = t => Slows(t, 20), Runs = t => ++frame % 10 < 4 || t < 23.5 || t > 26 }.Play();
            Assert.IsTrue(shown.Max(s => s.Late) < 0.6, $"{shown.Max(s => s.Late)} s late, at {shown.OrderByDescending(s => s.Late).First().At} s");
            Assert.IsTrue(shown.All(s => s.Step > 0), "goes back");
        }

        [TestMethod]
        public void IsNotLateWhenTheSenderIsSlow()
        {
            var shown = new Flight { Interval = 0.1, Sender = t => 1000 + t * 0.4 }.Play().Where(s => s.At > 10).ToList();
            Assert.IsTrue(shown.All(s => s.Step > 0 && s.Step < 0.02), "jumps");
            Assert.IsTrue(shown.Count(s => s.HasNext) > shown.Count * 0.99, "stands still");
            Assert.IsTrue(shown.Max(s => s.Late) < 0.4, $"{shown.Max(s => s.Late)} s late");
        }

        /// <summary>
        /// A kerbal on a ladder is sent every 50 ms and the craft every 150 ms. Both are shown at one moment, so the clock has to wait for
        /// the messages of the craft, and nobody may notice when the player gets it or loses it.
        /// </summary>
        [TestMethod]
        public void WaitsForTheSlowestCraftOfThePlayer()
        {
            var flight = new Flight { SecondInterval = 0.15, SecondFrom = 20, SecondUntil = 40 };
            var shown = flight.Play();
            IsSmooth(shown);
            Assert.IsTrue(shown.All(s => s.Step >= Frame * 0.7 && s.Step <= Frame * 1.3), "shows how it waits longer");
            Assert.IsTrue(shown.Max(s => s.Late) < 0.5, $"{shown.Max(s => s.Late)} s late");
            Assert.IsTrue(shown.Where(s => s.At > 45).Max(s => s.Late) < 0.25, "waits for a craft that is gone");

            var ready = shown.Where(s => s.At > 23 && s.At < 40).ToList();
            var missing = ready.Count(s => 1000 + s.At - s.Late > flight.SecondShown.Last(m => m.At <= s.At).GameTime);
            Assert.IsTrue(missing < ready.Count * 0.01, $"in {missing} of {ready.Count} frames the craft has no next message");
        }

        /// <summary>
        /// A parked craft looks the same at any moment, so the kerbal who walks beside it need not be shown later.
        /// </summary>
        [TestMethod]
        public void DoesNotWaitForACraftThatStandsStill()
        {
            double Late(double speed)
            {
                var clock = new PlaybackClock();
                Guid kerbal = Guid.NewGuid(), rocket = Guid.NewGuid();
                for (var i = 0; i < 1000; i++)
                {
                    if (i % 3 == 0) clock.Received(kerbal, 1000 + i * Frame, i * Frame + 0.01, 1);
                    if (i % 8 == 0) clock.Received(rocket, 1000 + i * Frame, i * Frame + 0.01, speed);
                    clock.Advance(i * Frame + 0.015);
                }
                return 1000 + 999 * Frame - clock.Shown;
            }

            Assert.IsTrue(Late(0.02) < 0.18, $"{Late(0.02)} s late beside a parked craft");
            Assert.IsTrue(Late(5) > Late(0.02) + 0.04, $"{Late(0.02)} s late beside a parked craft and {Late(5)} s beside one that moves");
        }

        /// <summary>
        /// Fifty craft are sent in one moment. They do not make the game of that player any slower.
        /// </summary>
        [TestMethod]
        public void ManyCraftAreOneGame()
        {
            var clock = new PlaybackClock();
            var craft = Enumerable.Range(0, 50).Select(_ => Guid.NewGuid()).ToArray();
            double last = 0;
            for (var i = 0; i < 1500; i++)
            {
                var now = i * Frame;
                if (i % 5 == 0) foreach (var id in craft) clock.Received(id, 1000 + now, now + 0.01);
                var shown = clock.Advance(now + 0.015);
                if (i > 250) Assert.AreEqual(Frame, shown - last, Frame * 0.3);
                last = shown;
            }
        }

        /// <summary>
        /// When a player takes over a craft, the last messages of the one before are still under way, and that clock can be ahead.
        /// </summary>
        [TestMethod]
        public void TheCraftOfAnotherPlayerDoesNotDisturbTheOwnOnes()
        {
            var clock = new PlaybackClock();
            Guid own = Guid.NewGuid(), taken = Guid.NewGuid();
            for (var i = 0; i < 1500; i++)
            {
                var now = i * Frame;
                if (i % 5 == 0) clock.Received(own, 1000 + now, now + 0.01);
                if (i >= 500 && i % 5 == 0) clock.Received(taken, 1000 + now + (i < 520 ? 0.9 : 0), now + 0.01);
                var shown = clock.Advance(now + 0.015);
                if (i > 250) Assert.AreEqual(0.13, 1000 + now - shown, 0.1, $"at {now} s");
            }
        }

        /// <summary>
        /// Seven pictures a second, so the game runs at a quarter of its speed and says something every 150 ms at most.
        /// </summary>
        [TestMethod]
        public void IsNotLateWhenAnotherGameCrawls()
        {
            var shown = new Flight { Interval = 0.15, SecondInterval = 0.3, Sender = t => 1000 + t * 0.27 }.Play().Where(s => s.At > 5).ToList();
            Assert.IsTrue(shown.All(s => s.HasNext), "has to wait for the next message");
            Assert.IsTrue(shown.Max(s => s.Late) / 0.27 < 0.7, $"{shown.Max(s => s.Late) / 0.27} s late");
        }
    }
}
