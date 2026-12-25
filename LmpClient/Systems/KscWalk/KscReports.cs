using LmpClient.VesselUtilities;

namespace LmpClient.Systems.KscWalk
{
    /// <summary>
    /// A kerbal on foot at the space center hands in a report at once when the player keeps it, for as much science as a recovery brings. KSP lets it carry only
    /// one, and KSP 1.12 forgets that one when it recovers a kerbal in the ordinary suit of the men.
    /// </summary>
    internal static class KscReports
    {
        internal static void Kept(ModuleScienceExperiment experiment, ScienceData report)
        {
            var kerbal = experiment.vessel;
            if (!kerbal || !kerbal.isEVA || kerbal != FlightGlobals.ActiveVessel || !kerbal.LandedOrSplashed || VesselCommon.IsSpectating || !KscWalkSystem.IsNearLaunchPad(kerbal)) return;

            var subject = ResearchAndDevelopment.Instance ? ResearchAndDevelopment.GetSubjectByID(report.subjectID) : null;
            if (subject == null) return;
            experiment.DumpData(report);
            ResearchAndDevelopment.Instance.SubmitScienceData(report.dataAmount, report.scienceValueRatio, subject, 1f, kerbal.protoVessel);
        }
    }
}
