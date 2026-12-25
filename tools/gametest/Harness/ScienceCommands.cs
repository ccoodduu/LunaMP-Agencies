using KSP.UI.Screens.Flight.Dialogs;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpTestHarness
{
    /// <summary>
    /// What a kerbal on foot learns at the space center, with the buttons that a player has.
    /// </summary>
    internal static class ScienceCommands
    {
        private static bool _listens;
        private static readonly Listen Listener = new Listen();

        /// <summary>KSP's events do not take a static method.</summary>
        private class Listen
        {
            public readonly List<string> Seen = new List<string>();

            public void Recovered(ProtoVessel vessel, KSP.UI.Screens.MissionRecoveryDialog dialog, float score) => Seen.Add($"{vessel.vesselName}, dialog {dialog != null}: " +
                string.Join("; ", vessel.protoPartSnapshots.SelectMany(p => p.modules).SelectMany(m => m.moduleValues.GetNodes("ScienceData")).Select(d => d.GetValue("subjectID")).ToArray()));
        }

        private static ModuleScienceExperiment Report => FlightGlobals.ActiveVessel.FindPartModulesImplementing<ModuleScienceExperiment>().First(e => e.experimentID == "evaReport");

        /// <summary>
        /// Where the active kerbal stands, whether it can report, and what it carries
        /// </summary>
        public static object State()
        {
            if (!_listens)
            {
                _listens = true;
                GameEvents.onVesselRecoveryProcessing.Add(Listener.Recovered);
            }

            var state = new Dictionary<string, object> { ["science"] = ResearchAndDevelopment.Instance ? Math.Round(ResearchAndDevelopment.Instance.Science, 2) : (object)null };
            state["subjects"] = ResearchAndDevelopment.GetSubjects()?.Select(s => $"{s.id} {s.science}").ToList();
            state["recovered"] = Listener.Seen.ToList();
            if (!HighLogic.LoadedSceneIsFlight || FlightGlobals.ActiveVessel?.isEVA != true) return state;
            var kerbal = FlightGlobals.ActiveVessel;
            state["place"] = string.IsNullOrEmpty(kerbal.landedAt) ? ScienceUtil.GetExperimentBiome(kerbal.mainBody, kerbal.latitude, kerbal.longitude) : Vessel.GetLandedAtString(kerbal.landedAt);
            state["canReport"] = Report.Events["DeployExperiment"].active && Report.Events["DeployExperiment"].guiActive;
            state["carries"] = kerbal.FindPartModulesImplementing<IScienceDataContainer>().SelectMany(c => c.GetData().Select(d => $"{c.GetType().Name} {d.subjectID} {d.dataAmount}")).ToList();
            state["asks"] = ExperimentsResultDialog.Instance != null;
            return state;
        }

        /// <summary>
        /// The button EVA Report of the kerbal
        /// </summary>
        public static object MakeReport()
        {
            if (!Report.Events["DeployExperiment"].active) throw new InvalidOperationException("The kerbal has no button for a report");
            Report.Events["DeployExperiment"].Invoke();
            return null;
        }

        /// <summary>
        /// The button Keep of the window with the report
        /// </summary>
        public static object Keep()
        {
            var page = ExperimentsResultDialog.Instance.currentPage;
            page.OnKeepData(page.pageData);
            ExperimentsResultDialog.Instance.Dismiss();
            return null;
        }
    }
}
