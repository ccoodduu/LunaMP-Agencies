using Server.Command.Command;
using Server.Context;
using Server.Log;
using System;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Command
{
    public class CommandHandler
    {
        /// <summary>
        /// "/changesettings GeneralSettings AdminPassword ..." must not end up in a log that somebody posts to get help.
        /// </summary>
        private static readonly Regex Secret = new Regex("password|webhook", RegexOptions.IgnoreCase);

        static CommandHandler() => RegisterCommands();

        public static readonly ConcurrentDictionary<string, CommandDefinition> Commands =
            new ConcurrentDictionary<string, CommandDefinition>();

        private static void RegisterCommands()
        {
            //Register the server Commands
            RegisterCommand("ban", new BanPlayerCommand().Execute, "Bans someone from the server");
            RegisterCommand("changesettings", new ChangeSettingsCommand().Execute, "Changes the server settings");
            RegisterCommand("cleancontracts", new CleanContractsCommand().Execute, "Moves finished contracts from CONTRACTS to CONTRACTS_FINISHED, freeing offered-contract slots");
            RegisterCommand("clearvessels", new ClearVesselsCommand().Execute, "Clears ALL SPECIFIED vessels from universe");
            RegisterCommand("connectionstats", new ConnectionStatsCommand().Execute, "Displays network traffic usage");
            RegisterCommand("countclients", new CountClientsCommand().Execute, "Counts connected clients");
            RegisterCommand("dekessler", new DekesslerCommand().Execute, "Clears out debris from the server, except debris a player is actively tracking (loaded near a player)");
            RegisterCommand("help", new DisplayHelpCommand().Execute, "Displays this help");
            RegisterCommand("kick", new KickCommand().Execute, "Kicks a player from the server");
            RegisterCommand("listclients", new ListClientsCommand().Execute, "Lists connected clients");
            RegisterCommand("listlocks", new ListLocksCommand().Execute, "Lists current locks");
            RegisterCommand("nukeksc", new NukeCommand().Execute, "Clears ALL vessels from KSC and the runway");
            RegisterCommand("setfunds", new SetFundsCommand().Execute, "Set funds value");
            RegisterCommand("setscience", new SetScienceCommand().Execute, "Set science value");
            RegisterCommand("preset", new PresetCommand().Execute, "Writes a set of agency settings to GeneralSettings.xml. Usage: /preset [name]; without a name it lists them");
            RegisterCommand("requiremods", new RequireModsCommand().Execute, "Everybody needs the mods of a connected player from now on, except graphics. Usage: /requiremods <player> [+mod] [-mod]");
            RegisterCommand("restartserver", new RestartServerCommand().Execute, "Restarts the server");
            RegisterCommand("stopserver", new StopServerCommand().Execute, "Saves everything and stops the server");
            RegisterCommand("savepoint", new SavePointCommand().Execute, "Saves the universe as a restore point that stays until you delete it. Usage: /savepoint [name]");
            RegisterCommand("listpoints", new ListPointsCommand().Execute, "Lists the restore points");
            RegisterCommand("goback", new GoBackCommand().Execute, "Restarts the server with the universe of a restore point. Usage: /goback <number or name>");
            RegisterCommand("report", new ReportCommand().Execute, "Collects the logs of all games and of the server in one file, for whoever looks for a fault. Usage: /report [what went wrong]");
            RegisterCommand("say", new SayCommand().Execute, "Broadcasts a message to clients");
            RegisterCommand("vessel", new VesselCommand().Execute, "Vessel related commands. Usage: /vessel info [name/guid]");
            RegisterCommand("backup", new BackupCommand().Execute, "Backup related commands. Usage: /backup [now]");

            RegisterCommand("assignlaunchsite", new AssignLaunchSiteCommand().Execute, "Assigns or moves an exclusive launch site. Usage: /assignlaunchsite <agency> <site>; quote names with spaces");
            RegisterCommand("unassignlaunchsite", new UnassignLaunchSiteCommand().Execute, "Removes a matching assignment. Usage: /unassignlaunchsite <agency> <site>");
            RegisterCommand("listlaunchsites", new ListLaunchSitesCommand().Execute, "Lists launch-site ownership. Usage: /listlaunchsites [agency]");

            // Agency commands (fork feature)
            RegisterCommand("listagencies", new ListAgenciesCommand().Execute, "Lists all agencies with summary info");
            RegisterCommand("agencyinfo", new AgencyInfoCommand().Execute, "Dumps full info for one agency. Usage: /agencyinfo <name|id>");
            RegisterCommand("createagency", new CreateAgencyCommand().Execute, "Creates an agency. Usage: /createagency <name> [ownerUniqueId] [ownerDisplayName]");
            RegisterCommand("deleteagency", new DeleteAgencyCommand().Execute, "Deletes an agency. Usage: /deleteagency <name|id> [--force]");
            RegisterCommand("renameagency", new RenameAgencyCommand().Execute, "Renames an agency. Usage: /renameagency <name|id> <newName>");
            RegisterCommand("moveplayeragency", new MovePlayerAgencyCommand().Execute, "Moves a player into an agency. Usage: /moveplayeragency <playerUniqueId> <name|id>");
            RegisterCommand("transferagencyowner", new TransferAgencyOwnerCommand().Execute, "Transfers agency ownership. Usage: /transferagencyowner <name|id> <newOwnerUniqueId>");
            RegisterCommand("setagencyfunds", new SetAgencyFundsCommand().Execute, "Sets an agency's funds. Usage: /setagencyfunds <name|id> <value>");
            RegisterCommand("setagencyscience", new SetAgencyScienceCommand().Execute, "Sets an agency's science. Usage: /setagencyscience <name|id> <value>");
            RegisterCommand("setagencyrep", new SetAgencyReputationCommand().Execute, "Sets an agency's reputation. Usage: /setagencyrep <name|id> <value>");
            RegisterCommand("unlockagencytech", new UnlockAgencyTechCommand().Execute, "Force-unlocks a tech node for an agency. Usage: /unlockagencytech <name|id> <techNodeId>");
            RegisterCommand("completeagencycontract", new CompleteAgencyContractCommand().Execute, "Force-completes a contract for an agency. Usage: /completeagencycontract <name|id> <contractGuid>");
            RegisterCommand("cancelagencycontract", new CancelAgencyContractCommand().Execute, "Force-cancels a contract for an agency. Usage: /cancelagencycontract <name|id> <contractGuid>");
        }

        private static TextReader Input => Supervisor.IsPresent ? Supervisor.Input : Console.In;

        /// <summary>
        /// We receive the console inputs with a pipe
        /// </summary>
        public static async Task ThreadMainAsync()
        {
            try
            {
                while (ServerContext.ServerRunning)
                {
                    var input = Input.ReadLine();
                    if (input == null)
                    {
                        if (Supervisor.IsPresent)
                        {
                            LunaLog.Normal("The process that started the server is gone, so the server ends too");
                            await MainServer.ExitAsync();
                            break;
                        }
                        LunaLog.Normal("End of stdin, stopping command listener");
                        break;
                    }
                    if (!string.IsNullOrEmpty(input))
                    {
                        LunaLog.Normal($"Command input: {(Secret.IsMatch(input) ? "(not shown, because it may contain a secret)" : input)}");
                        if (!string.IsNullOrEmpty(input))
                        {
                            if (input.StartsWith("/"))
                            {
                                HandleServerInput(input.Substring(1));
                            }
                            else
                            {
                                Commands["say"].Func(input);
                            }
                        }
                    }

                    //We only accept a command once every 500ms
                    await Task.Delay(500);
                }
            }
            catch (Exception e)
            {
                if (ServerContext.ServerRunning && !(e is ThreadAbortException))
                {
                    LunaLog.Fatal($"Error in command handler thread, Exception: {e}");
                    throw;
                }
            }
        }

        public static void HandleServerInput(string input)
        {
            var commandPart = input;
            var argumentPart = "";
            if (commandPart.Contains(" "))
            {
                if (commandPart.Length > commandPart.IndexOf(' ') + 1)
                    argumentPart = commandPart.Substring(commandPart.IndexOf(' ') + 1);
                commandPart = commandPart.Substring(0, commandPart.IndexOf(' '));
            }
            if (commandPart.Length > 0)
                if (Commands.ContainsKey(commandPart))
                    try
                    {
                        Commands[commandPart].Func(argumentPart);
                    }
                    catch (Exception e)
                    {
                        LunaLog.Error($"Error handling server command {commandPart}, Exception {e}");
                    }
                else
                    LunaLog.Normal($"Unknown server command: {commandPart}");
        }

        private static void RegisterCommand(string command, Func<string, bool> func, string description)
        {
            var cmd = new CommandDefinition(command, func, description);
            if (!Commands.ContainsKey(command))
                Commands.TryAdd(command, cmd);
        }
    }
}
