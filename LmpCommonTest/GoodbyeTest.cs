using Lidgren.Network;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;

namespace LmpCommonTest
{
    /// <summary>
    /// Nobody answers a goodbye. When it is lost, the other side waits for a timeout and never reads why the connection ended.
    /// </summary>
    [TestClass]
    public class GoodbyeTest
    {
        private const byte Goodbye = 135;

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        [Timeout(30000)]
        public void TheReasonArrivesWhenTheFirstPacketsAreLost(bool serverLeaves)
        {
            var server = new NetServer(new NetPeerConfiguration("goodbye") { LocalAddress = IPAddress.Loopback });
            var client = new NetClient(new NetPeerConfiguration("goodbye"));
            server.Start();
            client.Start();
            using var line = new Line(new IPEndPoint(IPAddress.Loopback, server.Port), 2);
            try
            {
                client.Connect(new IPEndPoint(IPAddress.Loopback, line.Port));
                Until(NetConnectionStatus.Connected, client);
                Until(NetConnectionStatus.Connected, server);

                if (serverLeaves) server.Connections[0].Disconnect("the mods changed");
                else client.Disconnect("the mods changed");
                Assert.AreEqual("the mods changed", Until(NetConnectionStatus.Disconnected, serverLeaves ? client : server));
                Assert.AreEqual(2, line.Lost);
            }
            finally
            {
                client.Shutdown("over");
                server.Shutdown("over");
            }
        }

        private static string Until(NetConnectionStatus status, NetPeer peer)
        {
            while (true)
            {
                var message = peer.WaitMessage(1000);
                if (message?.MessageType == NetIncomingMessageType.StatusChanged && message.ReadByte() == (byte)status) return message.ReadString();
            }
        }

        /// <summary>
        /// Between a client and the server. Loses the first goodbyes
        /// </summary>
        private sealed class Line : IDisposable
        {
            private readonly Socket _socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            private readonly EndPoint _server;
            private readonly int _toLose;
            private EndPoint _client;

            public int Lost { get; private set; }
            public int Port => ((IPEndPoint)_socket.LocalEndPoint).Port;

            public Line(EndPoint server, int toLose)
            {
                _server = server;
                _toLose = toLose;
                _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                new Thread(Carry) { IsBackground = true }.Start();
            }

            private void Carry()
            {
                var data = new byte[65536];
                try
                {
                    while (true)
                    {
                        EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                        var length = _socket.ReceiveFrom(data, ref sender);
                        if (!sender.Equals(_server)) _client = sender;
                        if (data[0] == Goodbye && Lost < _toLose) Lost++;
                        else _socket.SendTo(data, length, SocketFlags.None, sender.Equals(_server) ? _client : _server);
                    }
                }
                catch (SocketException)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            }

            public void Dispose() => _socket.Dispose();
        }
    }
}
