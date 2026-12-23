using LmpCommon.Hosting;
using Server.Context;
using Server.Log;
using Server.Utilities;
using System;
using System.IO;
using System.Threading.Tasks;

namespace Server.Hosting
{
    /// <summary>
    /// Keeps other servers out of this folder, tells a game on this computer about this server, and stops when the game that started it asks.
    /// </summary>
    internal static class OwnFolder
    {
        private static readonly string Game = Environment.GetEnvironmentVariable(ServerFolder.GameVariable) ?? "";
        private static readonly string Start = Environment.GetEnvironmentVariable(ServerFolder.StartVariable) ?? "";
        private static ServerFolder _folder;
        private static FileStream _held;

        public static bool StartedByGame => Start.Length > 0;

        public static void Take()
        {
            _folder = new ServerFolder(ServerContext.DataDirectory);
            if (!_folder.TryTake(out _held)) throw new HandledException($"Another server already runs in {ServerContext.DataDirectory}");
            _folder.RemoveOldRequests(Start);
            Tell(0, false);
        }

        public static void Ready(int port, Func<Task> stop)
        {
            Tell(port, true);
            if (StartedByGame) _ = StopWhenAskedAsync(stop);
        }

        private static void Tell(int port, bool ready) => _folder.Tell(new RunningServer { Game = Game, Start = Start, Port = port, Ready = ready });

        private static async Task StopWhenAskedAsync(Func<Task> stop)
        {
            while (!_folder.IsAskedToStop(Start)) await Task.Delay(500);
            LunaLog.Normal("The game that started this server asks it to stop");
            await stop();
        }
    }
}
