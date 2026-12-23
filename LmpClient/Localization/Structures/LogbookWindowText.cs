using LmpCommon.Logbook;

namespace LmpClient.Localization.Structures
{
    public class LogbookWindowText : MissionLogText
    {
        public string Title { get; set; } = "Goals and mission log";
        public string Button { get; set; } = "Goals";
        public string Goals { get; set; } = "Goals";
        public string Log { get; set; } = "Mission log";
        public string NoGoals { get; set; } = "Write down what you want to do next.";
        public string NoLog { get; set; } = "Launches, dockings, landings and records will be listed here.";
        public string Add { get; set; } = "Add";
        public string Change { get; set; } = "Change";
        public string Save { get; set; } = "Save";
        public string Cancel { get; set; } = "Cancel";
        public string Delete { get; set; } = "Delete";
    }
}
