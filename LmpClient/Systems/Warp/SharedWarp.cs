using HarmonyLib;
using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.Quicksave;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Time;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpClient.Systems.Warp
{
    /// <summary>
    /// The client side of <see cref="WarpMode.Shared"/>. The keys and buttons for warp become requests to the server, and the
    /// time comes from the plan that the server sends. See docs/design/shared-clock.md.
    /// </summary>
    public class SharedWarp : SubSystem<WarpSystem>
    {
        /// <summary>A vessel must be able to go on like this for so many real seconds, as the others need time to slow down</summary>
        private const double LookAheadSeconds = 2;
        private const int MaxRateIndexBeforeNewOrbit = 3;
        private const int FramesOnRails = 2;
        private const float SecondsBeforePause = 1;
        /// <summary>A game that is this far behind the plan, twice in a row and not less, runs on a computer that is too slow</summary>
        private const double MaxSecondsBehind = 1;

        private static readonly MethodInfo OnRailsLimit = AccessTools.Method(typeof(TimeWarp), "getMaxOnRailsRateIdx");

        private readonly ConcurrentQueue<SharedClockInfo> _received = new ConcurrentQueue<SharedClockInfo>();
        private ClockPlan _plan;
        private int _askedIndex;
        private double _sentLimit;
        private int _subspace;
        private int _setIndex;
        private float _refusedUntil;
        private bool _paused;
        private float _physicsRate = 1;
        private double _physicsLimit = SharedClock.MaxPhysicsRate;
        private double _lastBehind;
        private int _timesBehind;
        private float _nextLagCheck;

        public static bool Enabled => SettingsSystem.ServerSettings.WarpMode == WarpMode.Shared && MainSystem.NetworkState >= ClientState.Running;

        /// <summary>The latest state from the server, or null before the first</summary>
        public SharedClockInfo State { get; private set; }

        /// <summary>The clock waits for players who come back from a quicksave</summary>
        public bool StandsStill => State?.State == SharedClockState.Holding;

        /// <summary>The rate is being set from the plan, not by the player</summary>
        public bool Applying { get; private set; }

        /// <summary>
        /// How many times faster than usual this game simulates the vessels. The time comes from that simulation, and LMP keeps it on the
        /// plan by small changes of the speed.
        /// </summary>
        public float PhysicsRate
        {
            get => _physicsRate;
            private set
            {
                if (value == _physicsRate) return;
                _physicsRate = value;
                // KSP's limit for the time that one frame may simulate. The steps are longer, so it has to be too, or 3x would be 2.4x.
                Time.maximumDeltaTime = GameSettings.PHYSICS_FRAME_DT_LIMIT * value;
            }
        }

        public double Rate => _plan?.RateAt(TimeSyncSystem.ServerClockSec) ?? 1;

        private static string Me => SettingsSystem.CurrentSettings.PlayerName;

        public void Clear()
        {
            while (_received.TryDequeue(out _)) { }
            _plan = null;
            State = null;
            _sentLimit = 0;
            _paused = false;
            _physicsLimit = SharedClock.MaxPhysicsRate;
            PhysicsRate = 1;
        }

        /// <summary>Called on the network thread</summary>
        public void Receive(SharedClockInfo state) => _received.Enqueue(state);

        /// <summary>The first scene is ready, so this player can answer from now on</summary>
        public void Ready() => Send(SharedClockAction.Ready);

        public void Accept() => Send(SharedClockAction.Accept);

        public void Decline() => Send(SharedClockAction.Decline);

        public void Stop() => Send(SharedClockAction.Stop);

        /// <summary>This player is where the quicksave was made</summary>
        public void Back() => Send(SharedClockAction.Back);

        /// <summary>Without the players who are still missing</summary>
        public void GoOn() => Send(SharedClockAction.GoOn);

        /// <summary>
        /// KSP or the player wants another rate. Returns whether KSP may set it itself.
        /// </summary>
        public bool RateRequested(int index)
        {
            if (State == null) return index <= 0;
            var warp = TimeWarp.fetch;
            if (index <= 0)
            {
                if (State.State == SharedClockState.Idle) return true;
                if (State.State == SharedClockState.Warping || State.Proposer == Me) Stop();
                return false;
            }

            if (State.State == SharedClockState.Proposed && State.Proposer != Me)
            {
                Accept();
                return false;
            }

            var physics = TimeWarp.WarpMode == TimeWarp.Modes.LOW;
            var rates = physics ? warp.physicsWarpRates : warp.warpRates;
            if (State.State == SharedClockState.Warping && State.Physics != physics && State.Segment.Rate > 1)
            {
                System.DisplayMessage("Stop this warp first", 5f);
                return false;
            }

            // KSP counts from the rate it runs at, which stays the same until the others have answered.
            var step = index - TimeWarp.CurrentRateIndex;
            if (State.State == SharedClockState.Proposed && Math.Abs(step) == 1) index = _askedIndex + step;
            _askedIndex = Math.Max(0, Math.Min(index, rates.Length - 1));

            if (_askedIndex == 0) Stop();
            else if (State.State == SharedClockState.Warping && State.Physics == physics) Send(SharedClockAction.Wish, rates[_askedIndex]);
            else Send(SharedClockAction.Propose, rates[_askedIndex], physics ? 0 : State.Target, physics);
            return false;
        }

        /// <summary>
        /// "Warp here". Takes the fastest rate that still leaves a few seconds to see what happens.
        /// </summary>
        public void WarpTo(double target)
        {
            var remaining = target - Planetarium.GetUniversalTime();
            if (remaining <= 0) return;
            var rates = TimeWarp.fetch.warpRates;
            _askedIndex = 1;
            while (_askedIndex + 1 < rates.Length && remaining / rates[_askedIndex + 1] > 4) _askedIndex++;
            Send(SharedClockAction.Propose, rates[_askedIndex], target);
        }

        /// <summary>
        /// Runs in every physics frame, just before KSP adds the time of that frame.
        /// </summary>
        public void Follow()
        {
            Read();
            if (_plan == null || !HighLogic.LoadedSceneIsGame) return;

            var clock = TimeSyncSystem.ServerClockSec;
            var rate = _plan.RateAt(clock);
            if (rate < 1)
            {
                if (!System.CurrentlyWarping) Begin();
                SetTime(clock);
                if (HighLogic.LoadedSceneIsFlight) OrbitPhysicsManager.HoldVesselUnpack(FramesOnRails);
            }
            else if (rate > 1 && !_plan.IsPhysicsAt(clock))
            {
                if (!System.CurrentlyWarping) Begin();
                if (SetRate(rate))
                {
                    SetTime(clock);
                    IgnoreAcceleration();
                }
            }
            else if (System.CurrentlyWarping)
            {
                End(clock);
            }
            else if (rate > 1 || PhysicsRate > 1)
            {
                RunPhysics(rate, clock);
            }
            else
            {
                CorrectSubspace(clock);
            }
        }

        /// <summary>
        /// Nobody counts as warping here, because the vessels of the others move by their messages as usual.
        /// </summary>
        private void RunPhysics(double rate, double clock)
        {
            System.Subspaces[System.CurrentSubspace] = _plan.TimeAt(clock) - clock;
            if (HighLogic.LoadedSceneIsFlight && FlightGlobals.ready)
            {
                PhysicsRate = (float)rate;
                SetPhysicsStep(rate);
                CheckLag(rate, clock);
            }
            else
            {
                PhysicsRate = 1;
                if (rate > 1) SetTime(clock);
            }
        }

        private void SetPhysicsStep(double rate)
        {
            var warp = TimeWarp.fetch;
            var index = 0;
            while (index + 1 < warp.physicsWarpRates.Length && warp.physicsWarpRates[index + 1] <= rate) index++;
            var mode = index > 0 ? TimeWarp.Modes.LOW : warp.Mode;
            if (mode == warp.Mode && index == TimeWarp.CurrentRateIndex) return;
            Applying = true;
            try
            {
                warp.Mode = mode;
                TimeWarp.SetRate(index, true, false);
            }
            finally { Applying = false; }
        }

        /// <summary>
        /// One hitch does not count: the game runs up to 20 % faster until it is on the plan again.
        /// </summary>
        private void CheckLag(double rate, double clock)
        {
            if (rate <= 1 || Time.unscaledTime < _nextLagCheck) return;
            _nextLagCheck = Time.unscaledTime + 1;
            var behind = _plan.TimeAt(clock) - Planetarium.GetUniversalTime();
            _timesBehind = behind > MaxSecondsBehind && behind > _lastBehind - 0.1 * rate ? _timesBehind + 1 : 0;
            _lastBehind = behind;
            if (_timesBehind < 2) return;
            LunaLog.Log($"[LMP]: {behind:F1} s behind at {rate}x, this computer is too slow for it");
            _timesBehind = 0;
            _nextLagCheck += 2;
            SetPhysicsLimit(TimeWarp.fetch.physicsWarpRates.Where(r => r < rate).DefaultIfEmpty(1).Max());
        }

        private void SetPhysicsLimit(double limit)
        {
            if (limit == _physicsLimit) return;
            _physicsLimit = limit;
            Send(SharedClockAction.PhysicsLimit, limit);
        }

        /// <summary>
        /// Once a flight has loaded, KSP's own pause keeps everything as it is while the clock stands still. Physics does not run then,
        /// so this has to notice that the clock runs again.
        /// </summary>
        public void CheckPause()
        {
            Read();
            if (_plan == null || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || !FlightGlobals.ActiveVessel ||
                Time.timeSinceLevelLoad < SecondsBeforePause || QuicksaveSystem.Singleton.Homecoming.UnderWay) return;
            var pause = _plan.RateAt(TimeSyncSystem.ServerClockSec) < 1;
            if (pause == _paused) return;
            _paused = pause;
            Applying = true;
            try { FlightDriver.SetPause(pause, false); }
            finally { Applying = false; }
        }

        /// <summary>
        /// KSP ignores the stop key at normal speed, but it also answers a proposal.
        /// </summary>
        public void CheckKeys()
        {
            if (State != null && State.State == SharedClockState.Proposed && GameSettings.TIME_WARP_STOP.GetKeyDown()) Decline();
        }

        /// <summary>
        /// Tells the server when the vessel allows another rate than before.
        /// </summary>
        public void CheckLimit()
        {
            if (State == null) return;
            if (State.State == SharedClockState.Idle) SetPhysicsLimit(SharedClock.MaxPhysicsRate);
            var limit = Limit();
            if (limit == _sentLimit) return;
            _sentLimit = limit;
            Send(SharedClockAction.Limit, limit);
        }

        private void Read()
        {
            while (_received.TryDequeue(out var state)) Apply(state);
        }

        private void Apply(SharedClockInfo state)
        {
            if (State != null && state.Revision <= State.Revision) return;
            var before = State;
            State = state;
            if (_plan == null) _plan = new ClockPlan(state.Segment);
            else _plan.Add(state.Segment, TimeSyncSystem.ServerClockSec);
            LunaLog.Log($"[LMP]: Shared clock {state.Revision}: {state.State}, {state.Segment.Rate}x from {state.Segment.Start:F2}, slowest {state.Slowest}");
            Announce(before, state);
        }

        private void Announce(SharedClockInfo before, SharedClockInfo now)
        {
            if (before == null || before.State == now.State && before.Id == now.Id || now.State == SharedClockState.Warping || now.State == SharedClockState.Holding) return;
            var players = string.Join(", ", now.NoticePlayers);
            switch (now.State == SharedClockState.Proposed ? SharedClockNotice.None : now.Notice)
            {
                case SharedClockNotice.None:
                    if (now.Proposer != Me) System.DisplayMessage($"{now.Proposer} wants {(now.Physics ? "time to run faster" : "to warp")}. Press {GameSettings.TIME_WARP_INCREASE.primary} to accept or {GameSettings.TIME_WARP_STOP.primary} to decline.", 10f);
                    break;
                case SharedClockNotice.Declined:
                    System.DisplayMessage($"{players} does not want to warp now", 5f);
                    break;
                case SharedClockNotice.NoAnswer:
                    System.DisplayMessage($"No warp: no answer from {players}", 5f);
                    break;
                case SharedClockNotice.Withdrawn:
                    System.DisplayMessage($"{players} took back the warp", 5f);
                    break;
                case SharedClockNotice.Stopped:
                    System.DisplayMessage($"{players} stopped the warp", 5f);
                    break;
                case SharedClockNotice.Arrived:
                    System.DisplayMessage("The warp has reached its target", 5f);
                    break;
                case SharedClockNotice.Resumed:
                    System.DisplayMessage(players == "" ? "Everybody is back" : $"The clock runs again without {players}", 5f);
                    break;
            }
        }

        private void Begin()
        {
            _subspace = System.CurrentSubspace;
            _setIndex = 0;
            System.SetSubspaceSilently(-1);
        }

        private void End(double clock)
        {
            IgnoreAcceleration();
            SetTime(clock);
            SetRate(1);
            System.Subspaces[_subspace] = _plan.TimeAt(clock) - clock;
            System.SetSubspaceSilently(_subspace);
            TimeSyncSystem.Singleton.SetGameTime(_plan.TimeAt(clock));
            WarpEvent.onTimeWarpStopped.Fire();
        }

        /// <summary>
        /// A warp may end while this player is still joining, after the subspace was sent
        /// </summary>
        private void CorrectSubspace(double clock)
        {
            var difference = _plan.TimeAt(clock) - clock;
            if (!System.Subspaces.TryGetValue(System.CurrentSubspace, out var known) || Math.Abs(known - difference) < 0.01) return;
            System.Subspaces[System.CurrentSubspace] = difference;
            TimeSyncSystem.Singleton.SetGameTime(_plan.TimeAt(clock));
        }

        private void SetTime(double clock)
        {
            var frame = Planetarium.fetch != null ? Planetarium.fetch.fixedDeltaTime * Planetarium.TimeScale : 0;
            Planetarium.SetUniversalTime(_plan.TimeAt(clock) - frame);
        }

        /// <summary>
        /// KSP calculates the acceleration from its own time steps. The steps of the plan differ a little, which looks like an
        /// engine that is on, and KSP would refuse to warp.
        /// </summary>
        private static void IgnoreAcceleration()
        {
            if (!HighLogic.LoadedSceneIsFlight) return;
            foreach (var vessel in FlightGlobals.VesselsLoaded) vessel.IgnoreGForces(5);
        }

        /// <summary>
        /// Puts KSP on the highest step that the rate and the own vessel allow. Returns whether the time may run faster here.
        /// </summary>
        private bool SetRate(double rate)
        {
            var warp = TimeWarp.fetch;
            if (warp == null || HighLogic.LoadedScene == GameScenes.EDITOR) return true;
            if (rate > 1 && TimeWarp.WarpMode == TimeWarp.Modes.LOW) return false;

            var index = 0;
            while (index + 1 < warp.warpRates.Length && warp.warpRates[index + 1] <= rate) index++;
            if (index > 0) index = OnRails(warp, index);

            // KSP lowered the rate itself. Raising it at once would put the vessel on and off its rails in every frame.
            if (TimeWarp.CurrentRateIndex < _setIndex)
            {
                _refusedUntil = Time.unscaledTime + 1;
                LogRefusal(warp, _setIndex);
            }

            if (index > TimeWarp.CurrentRateIndex && Time.unscaledTime < _refusedUntil) index = TimeWarp.CurrentRateIndex;
            _setIndex = index;
            if (index != TimeWarp.CurrentRateIndex)
            {
                if (TimeWarp.CurrentRateIndex == 0) PutOnRails();
                Applying = true;
                try { TimeWarp.SetRate(index, true, false); }
                finally { Applying = false; }
            }

            return index > 0;
        }

        /// <summary>
        /// KSP does this at the end of the frame. The plan has moved the planet by then, and the vessels would keep their old place
        /// in space, up to thousands of kilometers from where they belong.
        /// </summary>
        private static void PutOnRails()
        {
            if (!HighLogic.LoadedSceneIsFlight) return;
            foreach (var vessel in FlightGlobals.VesselsLoaded)
                if (!vessel.packed) vessel.GoOnRails();
        }

        private static double Limit()
        {
            var warp = TimeWarp.fetch;
            var vessel = FlightGlobals.ActiveVessel;
            if (warp == null || !HighLogic.LoadedSceneIsFlight || !FlightGlobals.ready || vessel == null || VesselCommon.IsSpectating) return double.MaxValue;
            if (TimeWarp.WarpMode == TimeWarp.Modes.LOW) return 1;

            var index = OnRails(warp, warp.warpRates.Length - 1);
            if (!vessel.LandedOrSplashed)
                while (index > 0 && !StaysSafe(warp, vessel.orbit, index)) index--;
            return index == warp.warpRates.Length - 1 ? double.MaxValue : warp.warpRates[index];
        }

        private static int OnRails(TimeWarp warp, int index) => (int)OnRailsLimit.Invoke(warp, new object[] { index, true, null });

        private static void LogRefusal(TimeWarp warp, int index)
        {
            var arguments = new object[] { index, true, null };
            OnRailsLimit.Invoke(warp, arguments);
            var vessel = FlightGlobals.ActiveVessel;
            LunaLog.Log($"[LMP]: KSP lowered the rate from step {index} to {TimeWarp.CurrentRateIndex}: {arguments[2]}, " +
                        $"{FlightGlobals.getAltitudeAtPos(vessel.transform.position, vessel.mainBody):F0} m measured, {vessel.orbit.altitude:F0} m in orbit, " +
                        $"{vessel.geeForce:F2} g, packed {vessel.packed}, time {Planetarium.GetUniversalTime():F1}");
        }

        private static bool StaysSafe(TimeWarp warp, Orbit orbit, int index)
        {
            var travel = LookAheadSeconds * warp.warpRates[index];
            var now = Planetarium.GetUniversalTime();
            if (index > MaxRateIndexBeforeNewOrbit && orbit.patchEndTransition != Orbit.PatchTransitionType.FINAL && orbit.EndUT - now < travel) return false;

            var body = orbit.referenceBody;
            var lowest = orbit.timeToPe > 0 && orbit.timeToPe < travel
                ? orbit.PeA
                : orbit.getRelativePositionAtUT(now + travel).magnitude - body.Radius;
            return lowest > (body.atmosphere ? body.atmosphereDepth : 0) && lowest >= warp.GetAltitudeLimit(index, body);
        }

        private void Send(SharedClockAction action, double rate = 0, double target = 0, bool physics = false) =>
            System.MessageSender.SendSharedClockRequest(action, State?.Id ?? 0, rate, target, physics);
    }
}
