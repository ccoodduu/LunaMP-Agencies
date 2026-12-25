using KSP.UI.Screens.Flight.Dialogs;
using LmpClient.VesselUtilities;

namespace LmpClient.Systems.KscWalk
{
    /// <summary>
    /// A kerbal on foot at the space center hands in at once what it has kept, for as much science as a recovery brings. KSP lets it carry only one report,
    /// and KSP 1.12 forgets that one when it recovers a kerbal in the ordinary suit of the men.
    /// </summary>
    internal static class KscReports
    {
        internal static void HandIn()
        {
            var kerbal = HighLogic.LoadedSceneIsFlight ? FlightGlobals.ActiveVessel : null;
            if (!kerbal || !kerbal.isEVA || kerbal.packed || !kerbal.LandedOrSplashed || VesselCommon.IsSpectating || !KscWalkSystem.IsNearLaunchPad(kerbal)) return;
            // While the window is open the player has not decided yet.
            if (!ResearchAndDevelopment.Instance || ExperimentsResultDialog.Instance) return;

            foreach (var carrier in kerbal.FindPartModulesImplementing<IScienceDataContainer>())
                foreach (var report in carrier.GetData())
                {
                    var subject = ResearchAndDevelopment.GetSubjectByID(report.subjectID);
                    if (subject == null) continue;
                    carrier.DumpData(report);
                    ResearchAndDevelopment.Instance.SubmitScienceData(report.dataAmount, report.scienceValueRatio, subject, 1f, kerbal.protoVessel);
                }
        }
    }
}
