using LmpCommon.Time;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;

namespace LmpCommonTest
{
    [TestClass]
    public class LagWatchTest
    {
        private const double Frame = 0.48;
        /// <summary>LMP sets the clock of the game when it is further behind than this</summary>
        private const double SetsClockAt = 3.5;

        [TestMethod]
        public void ComputerThatKeepsUpIsNotTooSlow()
        {
            Assert.IsNull(FirstAnswer(3, 3));
        }

        [TestMethod]
        public void ComputerThatFallsBehindSlowlyIsTooSlow()
        {
            Assert.IsNotNull(FirstAnswer(3, 2.7));
        }

        [TestMethod]
        public void SettingTheClockDoesNotHideThatTheComputerIsTooSlow()
        {
            foreach (var speed in new[] { 0.5, 0.9, 1.3, 1.8, 2.2 })
            {
                var answer = FirstAnswer(3, speed);
                Assert.IsNotNull(answer, $"at {speed}x");
                Assert.IsTrue(answer < 6, $"at {speed}x only after {answer:F1} s");
            }
        }

        [TestMethod]
        public void OneHitchDoesNotCount()
        {
            var watch = new LagWatch();
            var behind = 3.0;
            for (var now = 0.0; now < 20; now += 0.02)
            {
                Assert.IsFalse(watch.IsTooSlow(3, behind, now), $"after {now:F1} s");
                behind = Math.Max(0, behind - 0.02 * 0.2 * 3);
            }
        }

        [TestMethod]
        public void OneHitchAfterWhichTheClockIsSetDoesNotCount()
        {
            var watch = new LagWatch();
            for (var now = 0.0; now < 20; now += 0.02)
            {
                if (now > 5 && now < 5.02) watch.Skipped(12);
                Assert.IsFalse(watch.IsTooSlow(3, 0, now), $"after {now:F1} s");
            }
        }

        [TestMethod]
        public void NothingCountsAtNormalSpeed()
        {
            Assert.IsNull(FirstAnswer(1, 0.3));
        }

        /// <summary>
        /// A game that manages only the given speed, with LMP setting its clock now and then.
        /// </summary>
        private static double? FirstAnswer(double rate, double speed)
        {
            var watch = new LagWatch();
            var behind = 0.0;
            for (var now = 0.0; now < 60; now += Frame)
            {
                if (watch.IsTooSlow(rate, behind, now)) return now;
                behind += (rate - speed) * Frame;
                if (behind <= SetsClockAt) continue;
                watch.Skipped(behind);
                behind = 0;
            }
            return null;
        }
    }
}
