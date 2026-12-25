using LmpCommon.Keys;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class KeyUseTest
    {
        private static readonly KeyMoment SpaceCenter = new KeyMoment(), Editor = new KeyMoment { InEditor = true }, Flight = new KeyMoment { InFlight = true },
            Rcs = new KeyMoment { InFlight = true, WithRcs = true }, OnFoot = new KeyMoment { InFlight = true, OnFoot = true };

        /// <summary>N in KSP as it comes</summary>
        [TestMethod]
        public void MovingBackwardsNeedsRcs()
        {
            Assert.IsTrue(KeyUse.Works("TRANSLATE_BACK", Rcs));
            Assert.IsFalse(KeyUse.Works("TRANSLATE_BACK", Flight));
            Assert.IsFalse(KeyUse.Works("TRANSLATE_BACK", Editor));
        }

        /// <summary>Y with the German keys that KSP brings</summary>
        [TestMethod]
        public void FullThrottleNeedsAFlight()
        {
            Assert.IsTrue(KeyUse.Works("THROTTLE_FULL", Flight));
            Assert.IsFalse(KeyUse.Works("THROTTLE_FULL", SpaceCenter));
            Assert.IsFalse(KeyUse.Works("THROTTLE_FULL", Editor));
        }

        [TestMethod]
        public void EachPlaceHasItsOwnKeys()
        {
            Assert.IsTrue(KeyUse.Works("Editor_modeRoot", Editor));
            Assert.IsFalse(KeyUse.Works("Editor_modeRoot", Flight));
            Assert.IsTrue(KeyUse.Works("EVA_Board", OnFoot));
            Assert.IsFalse(KeyUse.Works("EVA_Board", Flight));
            foreach (var moment in new[] { SpaceCenter, Editor, Flight, OnFoot }) Assert.IsTrue(KeyUse.Works("CAMERA_RESET", moment));
        }
    }
}
