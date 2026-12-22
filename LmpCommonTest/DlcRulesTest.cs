using LmpCommon.Dlc;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace LmpCommonTest
{
    [TestClass]
    public class DlcRulesTest
    {
        [DataTestMethod]
        [DataRow("SquadExpansion/Serenity/Parts/Robotics/hinge_01/hinge_01", KspDlc.BreakingGround)]
        [DataRow("SquadExpansion/MakingHistory/Parts/Engine/LiquidEngineRE-I2/LiquidEngineRE-I2", KspDlc.MakingHistory)]
        [DataRow("SquadExpansion/Unknown/Parts/x/x", KspDlc.None)]
        [DataRow("Squad/Parts/Aero/basicFin/basicFin", KspDlc.None)]
        [DataRow("SomeMod/SquadExpansion/Serenity/x", KspDlc.None)]
        [DataRow("", KspDlc.None)]
        [DataRow(null, KspDlc.None)]
        public void APartBelongsToTheDlcOfItsFolder(string url, KspDlc dlc) => Assert.AreEqual(dlc, DlcRules.OfPart(url));

        [TestMethod]
        public void FoldersAreCombined()
        {
            Assert.AreEqual(KspDlc.All, DlcRules.FromFolders(new[] { "Serenity", "MakingHistory", "Other" }));
            Assert.AreEqual(KspDlc.None, DlcRules.FromFolders(null));
        }

        [DataTestMethod]
        [DataRow(KspDlc.None, "")]
        [DataRow(KspDlc.MakingHistory, "Making History")]
        [DataRow(KspDlc.All, "Making History and Breaking Ground")]
        public void TitlesAreForPlayers(KspDlc dlcs, string titles) => Assert.AreEqual(titles, DlcRules.Titles(dlcs));
    }
}
