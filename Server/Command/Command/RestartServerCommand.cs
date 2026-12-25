using LmpCommon.Connection;
using Server.Command.Command.Base;
using Server.Log;

namespace Server.Command.Command
{
    public class RestartServerCommand : SimpleCommand
    {
        //Executes the RestartServerCommand
        public override bool Execute(string commandArgs)
        {
            if (!Supervisor.IsPresent)
            {
                LunaLog.Error("This server cannot restart itself, because it runs in a debugger.");
                return false;
            }

            //Restart server
            _ = MainServer.RestartAsync(ConnectionProblems.ServerRestarts);
            return true;
        }
    }

    public class StopServerCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            _ = MainServer.ExitAsync();
            return true;
        }
    }
}
