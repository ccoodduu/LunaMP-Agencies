using Server.Command.Command.Base;
using Server.Log;
using Server.RestorePoints;
using System.Linq;

namespace Server.Command.Command
{
    public class SavePointCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var name = RestorePoint.CleanName(commandArgs);
            if (name == "" && commandArgs.Trim() != "")
            {
                LunaLog.Normal("A name needs at least one letter.");
                return false;
            }

            return RestorePointSystem.Save(null, name == "" ? "by hand" : name) != null;
        }
    }

    public class ListPointsCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            foreach (var line in RestorePointSystem.Describe()) LunaLog.Normal(line);
            return true;
        }
    }

    public class GoBackCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var point = RestorePointSystem.Find(commandArgs);
            if (point != null) return RestorePointSystem.GoBack(point);
            LunaLog.Normal(commandArgs.Trim() == "" ? "Usage: /goback <number or name>" : $"There is no restore point '{commandArgs.Trim()}'.");
            foreach (var line in RestorePointSystem.Describe().Take(20)) LunaLog.Normal(line);
            return false;
        }
    }
}
