using Lidgren.Network;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.ModuleStore.Patching;
using LmpClient.Systems.Network;
using LmpCommon;
using LmpCommon.Connection;
using LmpCommon.Enums;
using LmpCommon.Message.Base;
using System;
using System.Net;
using System.Threading;
using UniLinq;

namespace LmpClient.Network
{
    public class NetworkConnection
    {
        private static readonly object DisconnectLock = new object();
        public static volatile bool ResetRequested;
        private static int _attempt;

        /// <summary>
        /// Disconnects the network system. You should kill threads ONLY from main thread
        /// </summary>
        /// <param name="reason">Reason</param>
        public static void Disconnect(string reason = "unknown")
        {
            LmpClient.Diagnostics.PlaytestDiagnostics.Write("client.network.disconnect-request", () => $"state={MainSystem.NetworkState} reasonPresent={!string.IsNullOrEmpty(reason)}");
            lock (DisconnectLock)
            {
                if (MainSystem.NetworkState > ClientState.Disconnected)
                {
                    //DO NOT set networkstate as disconnected as we are in another thread!
                    MainSystem.NetworkState = ClientState.DisconnectRequested;

                    LunaLog.Log($"[LMP]: Disconnected, reason: {reason}");
                    if (!HighLogic.LoadedSceneIsEditor && !HighLogic.LoadedSceneIsFlight)
                    {
                        MainSystem.Singleton.ForceQuit = true;
                    }
                    else
                    {
                        //User is in flight so just display a message but don't force them to main menu...
                        NetworkSystem.DisplayDisconnectMessage = true;
                    }

                    ConnectionWords.Ended(reason);
                    LunaScreenMsg.ForgetWaiting();

                    NetworkMain.ClientConnection.Disconnect(reason);
                    NetworkMain.ClientConnection.Shutdown(reason);
                    NetworkMain.ResetConnectionStaticsAndQueues();
                }
            }
        }

        public static void ConnectToServer(string hostname, int port, string password)
        {
            var endpoints = LunaNetUtils.CreateAddressFromString(hostname)
                .Select(addr => new IPEndPoint(addr, port))
                .ToArray();
            if (endpoints.Length == 0)
            {
                LunaLog.LogError($"[LMP]: Hostname resolution failed, check for typos");
                ConnectionWords.Ended(ConnectionProblems.NoSuchAddress);
            }
            ConnectToServer(endpoints, password);
        }

        /// <summary>To the server of the last connection. Who came through a friend has another way.</summary>
        public static Action ConnectAgain { get; set; } = () => { };

        public static void ConnectToServer(IPEndPoint[] endpoints, string password)
        {
            if (MainSystem.NetworkState > ClientState.Disconnected || endpoints == null || endpoints.Length == 0)
                return;

            ConnectAgain = () => ConnectToServer(endpoints, password);
            MainSystem.NetworkState = ClientState.Connecting;
            var attempt = Interlocked.Increment(ref _attempt);

            SystemBase.TaskFactory.StartNew(() =>
            {
                while (!PartModuleRunner.Ready)
                {
                    MainSystem.Singleton.Status = string.Format(LocalizationContainer.ConnectionText.Preparing, PartModuleRunner.GetPercentage());
                    Thread.Sleep(50);
                }

                foreach (var endpoint in endpoints)
                {
                    if (endpoint == null)
                        continue;
                    MainSystem.Singleton.Status = string.Format(LocalizationContainer.ConnectionText.Connecting, $"{endpoint.Address}:{endpoint.Port}");
                    LunaLog.Log($"[LMP]: Connecting to {endpoint.Address} port {endpoint.Port}");

                    try
                    {
                        var client = NetworkMain.ClientConnection;

                        client.StartAndWait();

                        var outMsg = client.CreateMessage(password.GetByteCount());
                        outMsg.Write(password);

                        var conn = client.Connect(endpoint, outMsg);
                        if (conn == null)
                        {
                            // Lidgren says we're already connected, that's not possible
                            LunaLog.LogError($"[LMP]: Invalid connection state, connected without connection");
                            client.Disconnect("Invalid state");
                            break;
                        }
                        client.FlushSendQueue();

                        while (conn.Status == NetConnectionStatus.InitiatedConnect || conn.Status == NetConnectionStatus.None)
                        {
                            // Still trying to connect
                            Thread.Sleep(50);
                        }

                        // The next attempt can have begun already, and this one must not end it.
                        if (attempt != Volatile.Read(ref _attempt)) return;

                        if (client.ConnectionStatus == NetConnectionStatus.Connected)
                        {
                            LunaLog.Log($"[LMP]: Connected to {endpoint}");
                            MainSystem.NetworkState = ClientState.Connected;
                            break;
                        }
                        else
                        {
                            LunaLog.Log($"[LMP]: Initial connection timeout to {endpoint}");
                            client.Disconnect(ConnectionProblems.NoAnswer);
                        }
                    }
                    catch (Exception e)
                    {
                        NetworkMain.HandleDisconnectException(e);
                    }
                }

                if (attempt == Volatile.Read(ref _attempt) && MainSystem.NetworkState < ClientState.Connected)
                {
                    Disconnect(MainSystem.NetworkState == ClientState.Connecting ? ConnectionProblems.NoAnswer : ConnectionProblems.Cancelled);
                }
            });
        }
    }
}