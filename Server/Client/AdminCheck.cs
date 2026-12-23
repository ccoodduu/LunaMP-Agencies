using Server.Log;
using Server.Web;

namespace Server.Client
{
    /// <summary>
    /// The admin password as players give it in the game, with every order. It is the same as on the website, so wrong ones count together.
    /// </summary>
    public static class AdminCheck
    {
        public static LoginResult Check(ClientStructure client, string password)
        {
            var result = WebServer.Login.Check(client.Endpoint.Address, password, client.KnowsAdminPassword);
            if (result == LoginResult.Ok) client.KnowsAdminPassword = true;
            if (result == LoginResult.WrongPassword) LunaLog.Warning($"{client.PlayerName} gave a wrong admin password, from {client.Endpoint.Address}");
            return result;
        }
    }
}
