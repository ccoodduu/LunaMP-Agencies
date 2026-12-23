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
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// The crafts that several players build together. The server brings the changes into one order and passes them on. Nothing of it is saved.
    /// See docs/design/shared-editor.md
    /// </summary>
    public static class SharedEditorSystem
    {
        private const int MaxName = 256;

        private class SharedCraft
        {
            public Guid Id;
            public Guid AgencyId;
            public bool Sph;
            public string Name;
            public int Number = 1;
            public string Author;
            public byte[] Data;
            public readonly List<ClientStructure> Builders = new List<ClientStructure>();
        }

        private static readonly object CraftsLock = new object();
        private static readonly Dictionary<Guid, SharedCraft> Crafts = new Dictionary<Guid, SharedCraft>();

        public static void Open(ClientStructure client, EditorOpenMsgData open)
        {
            lock (CraftsLock)
            {
                if (open.CraftId == Guid.Empty || Crafts.ContainsKey(open.CraftId) || !IsAcceptable(client, open)) return;

                Leave(client, false);
                var craft = new SharedCraft { Id = open.CraftId, AgencyId = client.AgencyId, Sph = open.Sph };
                Crafts.Add(craft.Id, craft);
                craft.Builders.Add(client);
                Take(craft, client, open);
                LunaLog.Debug($"{client.PlayerName} lets others build along: {craft.Name}");
                SendCraft(craft, client);
                SendListToAll();
            }
        }

        public static void Join(ClientStructure client, Guid craftId)
        {
            lock (CraftsLock)
            {
                if (!Crafts.TryGetValue(craftId, out var craft) || !MayJoin(client, craft))
                {
                    SendList(client);
                    return;
                }

                if (!craft.Builders.Contains(client))
                {
                    Leave(client, false);
                    craft.Builders.Add(client);
                }

                SendCraft(craft, client);
                SendListToAll();
            }
        }

        public static void Leave(ClientStructure client, bool launched)
        {
            lock (CraftsLock)
            {
                var craft = Crafts.Values.FirstOrDefault(c => c.Builders.Contains(client));
                if (craft == null) return;

                craft.Builders.Remove(client);
                foreach (var builder in craft.Builders)
                {
                    var left = ServerContext.ServerMessageFactory.CreateNewMessageData<EditorLeaveMsgData>();
                    left.CraftId = craft.Id;
                    left.PlayerName = client.PlayerName;
                    left.Launched = launched;
                    MessageQueuer.SendToClient<EditorSrvMsg>(builder, left);
                }

                if (craft.Builders.Count == 0) Crafts.Remove(craft.Id);
                SendListToAll();
            }
        }

        /// <summary>
        /// A change that was made on an older craft is not taken. Its author already has the newer one on the way, and sends the change again
        /// on top of that.
        /// </summary>
        public static void Change(ClientStructure client, EditorCraftMsgData change)
        {
            lock (CraftsLock)
            {
                if (!Crafts.TryGetValue(change.CraftId, out var craft) || !craft.Builders.Contains(client) || change.Number != craft.Number ||
                    !IsAcceptable(client, change)) return;

                var oldName = craft.Name;
                Take(craft, client, change);
                craft.Number++;
                foreach (var builder in craft.Builders) SendCraft(craft, builder);
                if (craft.Name != oldName) SendListToAll();
            }
        }

        public static void SendList(ClientStructure client)
        {
            lock (CraftsLock)
            {
                var list = ServerContext.ServerMessageFactory.CreateNewMessageData<EditorListMsgData>();
                list.Crafts = Crafts.Values.Where(c => MayJoin(client, c)).Select(c => new SharedCraftInfo
                {
                    Id = c.Id, Name = c.Name, Sph = c.Sph, Players = c.Builders.Select(b => b.PlayerName).ToArray()
                }).ToArray();
                MessageQueuer.SendToClient<EditorSrvMsg>(client, list);
            }
        }

        private static void SendListToAll()
        {
            foreach (var client in ServerContext.Clients.Values.Where(c => c.Authenticated)) SendList(client);
        }

        private static void SendCraft(SharedCraft craft, ClientStructure client)
        {
            var data = ServerContext.ServerMessageFactory.CreateNewMessageData<EditorCraftMsgData>();
            data.CraftId = craft.Id;
            data.PlayerName = craft.Author;
            data.Number = craft.Number;
            data.CraftName = craft.Name;
            data.Data = craft.Data;
            data.NumBytes = craft.Data.Length;
            MessageQueuer.SendToClient<EditorSrvMsg>(client, data);
        }

        private static void Take(SharedCraft craft, ClientStructure client, EditorCraftMsgData change)
        {
            craft.Name = change.CraftName;
            craft.Author = client.PlayerName;
            craft.Data = change.Data.Take(change.NumBytes).ToArray();
        }

        private static bool IsAcceptable(ClientStructure client, EditorCraftMsgData change)
        {
            if (change.NumBytes > 0 && change.NumBytes <= CraftText.MaxPacked && change.NumBytes <= change.Data.Length && change.CraftName.Length <= MaxName) return true;
            LunaLog.Warning($"The craft that {client.PlayerName} builds with others is not accepted: {change.NumBytes} bytes");
            return false;
        }

        /// <summary>
        /// In a career the members of an agency share the unlocked parts and pay together.
        /// </summary>
        private static bool MayJoin(ClientStructure client, SharedCraft craft) =>
            GeneralSettings.SettingsStore.GameMode == GameMode.Sandbox || client.AgencyId == craft.AgencyId;
    }
}
