using LmpCommon.Connection;
using LmpCommon.Enums;
using Server.Client;
using Server.Command.Command;
using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using System.Linq;
using System.Text.RegularExpressions;

namespace Server.System
{
    public partial class HandshakeSystem
    {
        private const int UnansweredPings = 3;

        public static bool PlayerNameIsValid(string playerName, out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrEmpty(playerName))
            {
                reason = ConnectionProblems.NameTooShort;
                return false;
            }

            if (playerName.Length > GeneralSettings.SettingsStore.MaxUsernameLength)
            {
                reason = ConnectionProblems.NameTooLong + GeneralSettings.SettingsStore.MaxUsernameLength;
                return false;
            }

            var regex = new Regex(@"^[-_a-zA-Z0-9]+$"); // Regex to only allow alphanumeric, dashes and underscore
            if (!regex.IsMatch(playerName))
            {
                reason = ConnectionProblems.NameCharacters;
                return false;
            }

            return true;
        }

        private bool CheckUsernameLength(ClientStructure client, string username, out string reason)
        {
            reason = string.Empty;
            if (!PlayerNameIsValid(username, out var validationReason))
            {
                if (validationReason.Contains("long") || validationReason.Contains("short"))
                {
                    reason = validationReason;
                    HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                    return false;
                }
            }

            return true;
        }

        private bool CheckServerFull(ClientStructure client, out string reason)
        {
            reason = string.Empty;
            if (ClientRetriever.GetActiveClientCount() >= GeneralSettings.SettingsStore.MaxPlayers)
            {
                reason = ConnectionProblems.ServerFull;
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
                return false;
            }
            return true;
        }

        private bool CheckPlayerIsBanned(ClientStructure client, string uniqueId, out string reason)
        {
            reason = string.Empty;
            if (BanPlayerCommand.GetBannedPlayers().Contains(uniqueId))
            {
                reason = ConnectionProblems.Banned;
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.PlayerBanned, reason);
                return false;
            }
            return true;
        }

        private bool CheckUsernameIsReserved(ClientStructure client, string playerName, out string reason)
        {
            reason = string.Empty;
            if (playerName == "Initial" || playerName == GeneralSettings.SettingsStore.ConsoleIdentifier)
            {
                reason = ConnectionProblems.ReservedName;
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                return false;
            }
            return true;
        }

        /// <summary>
        /// A player whose game crashed, or whose goodbye was lost, comes back before the server has noticed. The identifier alone does
        /// not prove who it is, as every player can read it. So the old connection only ends when nobody answers there any more
        /// </summary>
        private bool CheckPlayerIsAlreadyConnected(ClientStructure client, string playerName, string uniqueId, out string reason)
        {
            reason = string.Empty;
            var existingClient = ClientRetriever.GetClientByName(playerName);
            if (existingClient != null)
            {
                var samePlayer = existingClient.UniqueIdentifier == uniqueId;
                if (samePlayer && existingClient.Connection.SecondsWithoutAnswer > UnansweredPings * ServerContext.Config.PingInterval)
                {
                    LunaLog.Normal($"{playerName} is back and nobody answers on the old connection. Ending that one");
                    existingClient.DisconnectClient = true;
                    ClientConnectionHandler.DisconnectClient(existingClient, "Connected again");
                    return true;
                }

                reason = samePlayer ? ConnectionProblems.StillConnected : ConnectionProblems.NameTaken;
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                return false;
            }
            return true;
        }

        private bool CheckUsernameCharacters(ClientStructure client, string playerName, out string reason)
        {
            reason = string.Empty;
            if (!PlayerNameIsValid(playerName, out var validationReason))
            {
                if (validationReason.Contains("characters"))
                {
                    reason = validationReason;
                    HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                    return false;
                }
            }
            return true;
        }
    }
}
