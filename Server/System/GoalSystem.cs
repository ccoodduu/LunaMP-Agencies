using LmpCommon.Logbook;
using LmpCommon.Message.Data.Logbook;
using LmpCommon.Message.Server;
using Newtonsoft.Json;
using Server.Agency;
using Server.Client;
using Server.Context;
using Server.Server;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Server.System
{
    /// <summary>
    /// The goals of every agency. Any member adds, changes, ticks off and deletes them.
    /// </summary>
    public static class GoalSystem
    {
        private static readonly object Lock = new object();
        private static Dictionary<Guid, GoalList> _lists = new Dictionary<Guid, GoalList>();
        private static bool _changed;

        private static string FilePath => Path.Combine(ServerContext.UniverseDirectory, "Goals.json");

        public static void Load()
        {
            lock (Lock)
            {
                _lists = LogbookFile.Read<Dictionary<Guid, GoalList>>(FilePath);
                _changed = false;
            }
        }

        public static void Save()
        {
            lock (Lock)
            {
                if (!_changed) return;
                foreach (var gone in _lists.Keys.Where(id => id != Guid.Empty && !AgencyStore.Agencies.ContainsKey(id)).ToArray()) _lists.Remove(gone);
                AgencyVesselMap.AtomicWrite(FilePath, JsonConvert.SerializeObject(_lists, Formatting.Indented));
                _changed = false;
            }
        }

        public static void Change(ClientStructure client, LogbookGoalChangeMsgData change)
        {
            if (!Change(client.AgencyId, change.Action, change.GoalId, change.Text, client.PlayerName, WarpSystem.GetUniversalTime(client.Subspace))) return;
            foreach (var member in ClientRetriever.GetAuthenticatedClients().Where(c => c.AgencyId == client.AgencyId)) SendTo(member);
        }

        internal static bool Change(Guid agency, GoalAction action, Guid goal, string text, string player, double time)
        {
            lock (Lock)
            {
                if (!_lists.TryGetValue(agency, out var list)) _lists[agency] = list = new GoalList();
                if (!list.Apply(action, goal, text, player, time)) return false;
                return _changed = true;
            }
        }

        public static void SendTo(ClientStructure client)
        {
            var message = ServerContext.ServerMessageFactory.CreateNewMessageData<LogbookGoalsMsgData>();
            message.Goals = Of(client.AgencyId);
            MessageQueuer.SendToClient<LogbookSrvMsg>(client, message);
        }

        /// <summary>
        /// Copies, because another thread may change a goal while this one is sent or shown.
        /// </summary>
        public static Goal[] Of(Guid agency)
        {
            lock (Lock)
            {
                return !_lists.TryGetValue(agency, out var list) ? Array.Empty<Goal>() : list.Goals.Select(g => new Goal
                {
                    Id = g.Id, Text = g.Text, Player = g.Player, Done = g.Done, DoneBy = g.DoneBy, DoneTime = g.DoneTime
                }).ToArray();
            }
        }
    }
}
