using LmpCommon.Craft;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Editor;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// The crafts that several players build together. The server brings the changes into one order and passes them on. Nothing of it is saved.
    /// See docs/design/shared-editor.md
    /// </summary>
    public static class SharedEditorSystem
    {
        /// <summary>Everybody on the server gets the name.</summary>
        private const int MaxName = 250;

        private class Session
        {
            public Guid Id;
            public Guid AgencyId;
            public bool Sph;
            public SharedCraft Craft;
            public readonly List<ClientStructure> Clients = new List<ClientStructure>();
        }

        private static readonly object SessionsLock = new object();
        private static readonly Dictionary<Guid, Session> Sessions = new Dictionary<Guid, Session>();

        public static void Open(ClientStructure client, EditorOpenMsgData open)
        {
            lock (SessionsLock)
            {
                if (open.CraftId == Guid.Empty || Sessions.ContainsKey(open.CraftId)) return;
                Leave(client, false);
                if (!TryRead(client, open, out var craft)) return;

                var session = new Session { Id = open.CraftId, AgencyId = client.AgencyId, Sph = open.Sph, Craft = new SharedCraft(client.PlayerName, craft) };
                Sessions.Add(session.Id, session);
                session.Clients.Add(client);
                LunaLog.Debug($"{client.PlayerName} lets others build along: {session.Craft.Name}");
                SendCraft(session, client);
                SendListToAll();
            }
        }

        public static void Join(ClientStructure client, Guid craftId)
        {
            lock (SessionsLock)
            {
                if (!Sessions.TryGetValue(craftId, out var session) || !MayJoin(client, session))
                {
                    SendList(client);
                    return;
                }

                if (!session.Clients.Contains(client))
                {
                    Leave(client, false);
                    session.Clients.Add(client);
                    session.Craft.Join(client.PlayerName);
                }

                SendCraft(session, client);
                SendListToAll();
            }
        }

        public static void Leave(ClientStructure client, bool launched)
        {
            lock (SessionsLock)
            {
                var session = Sessions.Values.FirstOrDefault(s => s.Clients.Contains(client));
                if (session == null) return;

                session.Clients.Remove(client);
                var partsCameBack = session.Craft.Leave(client.PlayerName, out var lost);
                foreach (var builder in session.Clients)
                {
                    SendLeft(session.Id, client.PlayerName, launched, builder, lost.Select(CraftCheck.PartName).ToArray());
                    if (partsCameBack) SendCraft(session, builder);
                }

                if (session.Clients.Count == 0) Sessions.Remove(session.Id);
                SendListToAll();
            }
        }

        public static void Change(ClientStructure client, EditorCraftMsgData change)
        {
            lock (SessionsLock)
            {
                if (!Sessions.TryGetValue(change.CraftId, out var session) || !session.Clients.Contains(client) || change.Number != session.Craft.Number) return;
                if (!TryRead(client, change, out var craft))
                {
                    Leave(client, false);
                    return;
                }

                var oldName = session.Craft.Name;
                var wasHeld = session.Craft.HeldBy(client.PlayerName);
                if (!session.Craft.Change(client.PlayerName, change.Number, craft, change.InHand)) return;
                foreach (var builder in session.Clients) SendCraft(session, builder);
                if (session.Craft.Name != oldName || session.Craft.HeldBy(client.PlayerName) != wasHeld) SendListToAll();
            }
        }

        public static void Hold(ClientStructure client, EditorHandMsgData hand)
        {
            lock (SessionsLock)
            {
                if (Sessions.TryGetValue(hand.CraftId, out var session) && session.Craft.Hold(client.PlayerName, hand.InHand)) SendListToAll();
            }
        }

        public static void SendList(ClientStructure client)
        {
            lock (SessionsLock)
            {
                var list = ServerContext.ServerMessageFactory.CreateNewMessageData<EditorListMsgData>();
                list.Crafts = Sessions.Values.Where(s => MayJoin(client, s)).Select(s => new SharedCraftInfo
                {
                    Id = s.Id,
                    Name = s.Craft.Name,
                    Sph = s.Sph,
                    Players = s.Clients.Select(c => c.PlayerName).ToArray(),
                    Held = s.Clients.Select(c => s.Craft.HeldBy(c.PlayerName)).ToArray()
                }).ToArray();
                MessageQueuer.SendToClient<EditorSrvMsg>(client, list);
            }
        }

        private static void SendListToAll()
        {
            foreach (var client in ServerContext.Clients.Values.Where(c => c.Authenticated)) SendList(client);
        }

        private static void SendCraft(Session session, ClientStructure client)
        {
            var data = ServerContext.ServerMessageFactory.CreateNewMessageData<EditorCraftMsgData>();
            data.CraftId = session.Id;
            data.PlayerName = session.Craft.Author;
            data.Number = session.Craft.Number;
            data.InHand = new string[0];
            data.Data = CraftText.Pack(session.Craft.Craft);
            data.NumBytes = data.Data.Length;
            MessageQueuer.SendToClient<EditorSrvMsg>(client, data);
        }

        private static void SendLeft(Guid craftId, string player, bool launched, ClientStructure client, params string[] lost)
        {
            var left = ServerContext.ServerMessageFactory.CreateNewMessageData<EditorLeaveMsgData>();
            left.CraftId = craftId;
            left.PlayerName = player;
            left.Launched = launched;
            left.LostParts = lost;
            MessageQueuer.SendToClient<EditorSrvMsg>(client, left);
        }

        /// <summary>
        /// A craft with a fault would empty the editors of the others. Its author is told and does not take part any longer.
        /// </summary>
        private static bool TryRead(ClientStructure client, EditorCraftMsgData change, out string craft)
        {
            craft = null;
            string fault;
            try
            {
                fault = change.NumBytes > CraftText.MaxPacked ? "it is too large" : null;
                if (fault == null)
                {
                    craft = CraftText.Unpack(change.Data, change.NumBytes);
                    fault = CraftCheck.FindFault(craft, _ => true) ?? (CraftNode.Parse(craft)["ship"]?.Length > MaxName ? "its name is too long" : null);
                }
            }
            catch (InvalidDataException e)
            {
                fault = e.Message;
            }

            if (fault == null) return true;
            LunaLog.Warning($"The craft that {client.PlayerName} builds with others is not accepted: {fault}");
            SendLeft(change.CraftId, client.PlayerName, false, client);
            return false;
        }

        /// <summary>
        /// In a career the members of an agency share the unlocked parts and pay together.
        /// </summary>
        private static bool MayJoin(ClientStructure client, Session session) =>
            GeneralSettings.SettingsStore.GameMode == GameMode.Sandbox || client.AgencyId == session.AgencyId;
    }
}
