using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    /// <summary>
    /// Runs the shared clock of <see cref="WarpMode.Shared"/>. The only subspace follows its time, so everything that reads
    /// the subspace, like the backup and a joining player, gets the shared time.
    /// </summary>
    public static class SharedClockSystem
    {
        private static readonly object ClockLock = new object();
        private static SharedClock _clock;
        private static int _revision;

        public static bool Enabled => WarpSettings.SettingsStore.WarpMode == WarpMode.Shared;

        private static double Now => TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - TimeContext.StartTime.Ticks);

        public static void Reset()
        {
            lock (ClockLock) _clock = new SharedClock(WarpContext.LatestSubspace.Time);
        }

        /// <summary>What the website shows of the clock.</summary>
        public static SharedClockInfo Info
        {
            get { lock (ClockLock) return _clock.Describe(_revision); }
        }

        /// <summary>The clock stands still at this time until these players are back.</summary>
        public static void Hold(IEnumerable<string> players, double time)
        {
            if (!Enabled) return;
            lock (ClockLock)
            {
                _clock.Hold(players, time, Now);
                FollowClock();
            }
        }

        /// <summary>Who joins must know before the first scene whether the clock runs.</summary>
        public static void SendState(ClientStructure client)
        {
            if (!Enabled) return;
            lock (ClockLock) MessageQueuer.SendToClient<WarpSrvMsg>(client, Describe());
        }

        public static void HandleRequest(ClientStructure client, SharedClockRequestMsgData request)
        {
            if (!Enabled) return;
            lock (ClockLock)
            {
                var before = _clock.State;
                if (Apply(client.PlayerName, request, Now)) Publish(before);
            }
        }

        public static void Leave(ClientStructure client)
        {
            if (!Enabled) return;
            lock (ClockLock)
            {
                var before = _clock.State;
                if (_clock.Leave(client.PlayerName, Now)) Publish(before);
            }
        }

        public static async Task RunAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                if (Enabled)
                {
                    lock (ClockLock)
                    {
                        var before = _clock.State;
                        if (_clock.Tick(Now)) Publish(before);
                        FollowClock();
                    }
                }

                try
                {
                    await Task.Delay(100, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }

        private static bool Apply(string player, SharedClockRequestMsgData request, double now)
        {
            switch (request.Action)
            {
                case SharedClockAction.Ready:
                    _clock.Join(player);
                    return true;
                case SharedClockAction.Propose:
                    return _clock.Propose(player, request.Rate, request.Target, now, request.Physics);
                case SharedClockAction.Accept:
                    return _clock.Accept(player, request.Id, now);
                case SharedClockAction.Decline:
                    return _clock.Decline(player, request.Id, now);
                case SharedClockAction.Stop:
                    return _clock.Stop(player, request.Id, now);
                case SharedClockAction.Wish:
                    return _clock.Wish(player, request.Rate, now);
                case SharedClockAction.Limit:
                    return _clock.Limit(player, request.Rate, now);
                case SharedClockAction.PhysicsLimit:
                    return _clock.PhysicsLimit(player, request.Rate, now);
                case SharedClockAction.Back:
                    return _clock.Back(player, now);
                case SharedClockAction.GoOn:
                    return _clock.GoOn(player, now);
                default:
                    return false;
            }
        }

        private static void FollowClock()
        {
            var now = Now;
            WarpContext.LatestSubspace.Time = _clock.Plan.TimeAt(now) - now;
        }

        private static void Publish(SharedClockState before)
        {
            FollowClock();
            if (before != _clock.State)
                LunaLog.Debug($"Shared clock: {before} to {_clock.State}, asked by {_clock.Proposer}, {_clock.Notice} {string.Join(", ", _clock.NoticePlayers)}");

            MessageQueuer.SendToAllClients<WarpSrvMsg>(Describe());
        }

        private static SharedClockStateMsgData Describe()
        {
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<SharedClockStateMsgData>();
            msgData.Info = _clock.Describe(++_revision);
            return msgData;
        }
    }
}
