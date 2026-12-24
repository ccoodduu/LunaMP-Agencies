using LmpCommon.Aboard;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    /// <summary>
    /// Which kerbal a player is who comes aboard the vessel of a friend.
    /// </summary>
    [TestClass]
    public class RideTest
    {
        private static RideOffer OnThePad(int freeSeats, params string[] freeCrew) =>
            new RideOffer { IsAtSpaceCenter = true, FreeSeats = freeSeats, FreeCrew = freeCrew, AtHome = new[] { "Bob", "Val" } };

        private static string Who(RideOffer offer, string onFoot = null, AvatarMemory memory = null)
        {
            var refusal = RidePolicy.Choose(offer, onFoot, "Passenger", memory ?? new AvatarMemory(), out var kerbal, out var takesSeat);
            return refusal == RideRefusal.None ? $"{kerbal} {(takesSeat ? "gets in" : "is aboard")}" : refusal.ToString();
        }

        [TestMethod]
        public void OnThePadAFriendIsAKerbalOfTheCrewOrGetsIn()
        {
            Assert.AreEqual("Bill is aboard", Who(OnThePad(1, "Bill")));
            Assert.AreEqual("Bob gets in", Who(OnThePad(1)));
            Assert.AreEqual("NoSeat", Who(OnThePad(0)));
            var nobodyHome = OnThePad(1);
            nobodyHome.AtHome = new string[0];
            Assert.AreEqual("NoKerbalAtHome", Who(nobodyHome));
        }

        [TestMethod]
        public void WhoIsOnFootComesAsThatKerbal()
        {
            Assert.AreEqual("Val gets in", Who(OnThePad(1, "Bill"), "Val"));
            Assert.AreEqual("Bill is aboard", Who(OnThePad(0, "Bill"), "Val"), "without a seat Val stays outside");
            Assert.AreEqual("Bill is aboard", Who(new RideOffer { FreeSeats = 1, FreeCrew = new[] { "Bill" } }, "Val"), "the vessel is in space");
        }

        [TestMethod]
        public void NobodyGetsIntoAVesselThatHasLeft()
        {
            var inSpace = OnThePad(2, "Bill");
            inSpace.IsAtSpaceCenter = false;
            Assert.AreEqual("Bill is aboard", Who(inSpace));
            inSpace.FreeCrew = new string[0];
            Assert.AreEqual("HasLeft", Who(inSpace));
        }

        [TestMethod]
        public void NobodyBringsWhatIsNotPaid()
        {
            var paid = OnThePad(2, "Bill");
            paid.CrewIsPaid = true;
            Assert.AreEqual("Bill is aboard", Who(paid, "Val"));
            paid.FreeCrew = new string[0];
            Assert.AreEqual("PaidCrew", Who(paid));
        }

        [TestMethod]
        public void AFriendIsTheSameKerbalAsLastTime()
        {
            var memory = new AvatarMemory();
            memory.Remember("Bob", "Pilot");
            Assert.AreEqual("Val gets in", Who(OnThePad(1), memory: memory), "the pilot comes back to Bob");
            memory.Remember("Bob", "Passenger");
            Assert.AreEqual("Bob gets in", Who(OnThePad(1), memory: memory));
        }

        [DataTestMethod]
        [DataRow(true, true, true, true)]
        [DataRow(false, false, false, true, DisplayName = "a server without separate agencies")]
        [DataRow(false, true, false, false)]
        [DataRow(false, false, true, false)]
        public void OnlyThoseWhoShareKerbalsAndVesselsAreTogether(bool sameAgency, bool ownVessels, bool ownKerbals, bool together) =>
            Assert.AreEqual(together, RidePolicy.AreTogether(sameAgency, ownVessels, ownKerbals));
    }
}
