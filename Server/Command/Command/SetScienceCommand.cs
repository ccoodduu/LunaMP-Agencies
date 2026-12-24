using Server.Agency;
using Server.Command.Command.Base;
using Server.Command.Common;
using Server.Log;
using Server.System.Scenario;

namespace Server.Command.Command
{
    public class SetScienceCommand : SimpleCommand
    {
        //Executes the SetScienceCommand
        public override bool Execute(string commandArgs)
        {
            //Check parameter
            CommandSystemHelperMethods.SplitCommandParamArray(commandArgs, out var parameters);
            if (!CheckParameter(parameters)) return false;
            var science = parameters[0];
            var isFloat = float.TryParse(science, out var fScience);
            if (isFloat)
            {
                //Set science
                SetScience(fScience);
                return true;
            }
            else
            {
                LunaLog.Error($"Syntax error. Use valid number as parameter!");
                return false;
            }
        }

        //Sets given science value for every agency
        private static void SetScience(float science)
        {
            ScenarioDataUpdater.WriteScienceDataToFile(science);
            foreach (var agency in AgencyStore.Agencies.Values)
            {
                AgencySystem.SetAgencyScience(agency, science, "Server Command");
                AgencyScenarioUpdater.WriteScience(agency.Id, science);
                AgencyFanout.PushScienceToMembers(agency, science, "Server Command");
            }
            LunaLog.Debug($"Science received: {science} Reason: Server Command");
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
