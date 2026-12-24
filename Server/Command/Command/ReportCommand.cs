using LmpCommon.Report;
using Server.Command.Command.Base;
using Server.Log;
using Server.Reports;

namespace Server.Command.Command
{
    public class ReportCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var file = ReportSystem.BeginByHost(ReportFile.OneLine(commandArgs));
            if (file == null) LunaLog.Error("Another report is being made. Try again in a moment");
            return file != null;
        }
    }
}
