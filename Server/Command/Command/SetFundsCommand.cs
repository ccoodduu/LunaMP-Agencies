using Server.Agency;
using Server.Command.Command.Base;
using Server.Command.Common;
using Server.Log;
using Server.System.Scenario;

namespace Server.Command.Command
{
    public class SetFundsCommand : SimpleCommand
    {
        //Executes the SetFundsCommand
        public override bool Execute(string commandArgs)
        {
            //Check parameter
            CommandSystemHelperMethods.SplitCommandParamArray(commandArgs, out var parameters);
            if (!CheckParameter(parameters)) return false;
            var funds = parameters[0];
            var isDouble = double.TryParse(funds, out var dFunds);
            if (isDouble)
            {
                //Set funds
                SetFunds(dFunds);
                return true;
            }
            else
            {
                LunaLog.Error($"Syntax error. Use valid number as parameter!");
                return false;
            }
        }

        //Sets given funds value for every agency
        private static void SetFunds(double funds)
        {
            ScenarioDataUpdater.WriteFundsDataToFile(funds);
            foreach (var agency in AgencyStore.Agencies.Values)
            {
                AgencySystem.SetAgencyFunds(agency, funds, "Server Command");
                AgencyScenarioUpdater.WriteFunds(agency.Id, funds);
                AgencyFanout.PushFundsToMembers(agency, funds, "Server Command");
            }
            LunaLog.Debug($"Funds received: {funds} Reason: Server Command");
        }

        //Checks the given parameter
        private static bool CheckParameter(string[] parameters)
        {
            if (parameters == null || parameters.Length != 1)
            {
                LunaLog.Error($"Syntax error. Use valid number as parameter!");
                return false;
            }
            return true;
        }
    }
}
