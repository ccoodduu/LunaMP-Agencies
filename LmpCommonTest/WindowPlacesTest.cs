using LmpCommon.Windows;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Linq;

namespace LmpCommonTest
{
    [TestClass]
    public class WindowPlacesTest
    {
        private static readonly Area Altimeter = new Area(480, 0, 320, 85), Navball = new Area(495, 470, 290, 250), Status = new Area(832, 160, 320, 400);

        [TestMethod]
        public void AWindowStaysWhereItWantsToBeWhenNothingIsThere()
        {
            var wanted = new Area(430, 200, 420, 200);
            Assert.AreEqual(wanted, WindowPlaces.Find(wanted, 1280, 720, new Area[0], new[] { Altimeter, Navball }));
        }

        [TestMethod]
        public void AWindowMovesAwayFromTheOthers()
        {
            var place = WindowPlaces.Find(new Area(310, 50, 660, 620), 1280, 720, new[] { Status }, new Area[0]);
            Assert.AreEqual(0, place.Overlap(Status));
            Assert.IsTrue(place.X + place.Width <= Status.X && place.X >= 0, place.ToString());
        }

        /// <summary>
        /// Without room for all, KSP's instruments are covered rather than another window.
        /// </summary>
        [TestMethod]
        public void WithoutRoomItCoversAsLittleAsPossible()
        {
            var place = WindowPlaces.Find(new Area(400, 100, 660, 620), 1280, 720, new[] { Status }, new[] { Altimeter, Navball });
            Assert.AreEqual(0, place.Overlap(Status), place.ToString());
        }

        /// <summary>
        /// Three windows beside the status window. On the small screen there is not quite room for them.
        /// </summary>
        [DataTestMethod]
        [DataRow(1280, 720, 0.04f)]
        [DataRow(1920, 1080, 0)]
        public void WindowsThatOpenOneAfterTheOther(int width, int height, float covered)
        {
            var wanted = new[] { new Area(width / 10f, height / 2f - 150, 400, 300), new Area(width / 2f - 190, height * 0.2f, 380, 250) };
            var open = wanted.Aggregate(new[] { new Area(width * 0.9f - 320, height / 2f - 200, 320, 400) },
                (there, next) => there.Append(WindowPlaces.Find(next, width, height, there, new Area[0])).ToArray());
            for (var i = 1; i < open.Length; i++)
                Assert.IsTrue(open.Take(i).Sum(open[i].Overlap) <= covered * open[i].Width * open[i].Height, string.Join(", ", open));
        }

        [TestMethod]
        public void AWindowIsAtTheSameEdgeOfAnotherScreen()
        {
            var share = WindowPlaces.Share(1280 - 320, 320, 1280);
            Assert.AreEqual(1920 - 320, WindowPlaces.Position(share, 320, 1920));
            Assert.AreEqual((1920 - 320) / 2, WindowPlaces.Position(WindowPlaces.Share(480, 320, 1280), 320, 1920));
        }

        [TestMethod]
        public void NothingLeavesTheScreen()
        {
            Assert.AreEqual(new Area(960, 0, 320, 400), WindowPlaces.Inside(new Area(1200, -50, 320, 400), 1280, 720));
            Assert.AreEqual(new Area(0, 0, 320, 900), WindowPlaces.Inside(new Area(-5, 300, 320, 900), 1280, 720), "taller than the screen");
            Assert.AreEqual(0, WindowPlaces.Position(1, 2000, 1280));
            Assert.AreEqual(0, WindowPlaces.Share(5, 2000, 1280));
        }
    }
}
