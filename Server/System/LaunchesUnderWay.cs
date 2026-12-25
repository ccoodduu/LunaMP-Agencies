using Server.Agency;
using Server.System.Vessel;
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Server.System
{
    /// <summary>
    /// A launch reaches the server in pieces: first the crew leaves, and seconds later the vessel and its price follow. A restore point
    /// from between them would have the crew and the funds gone for nothing.
    /// </summary>
    public static class LaunchesUnderWay
    {
        private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
        /// <summary>The game tells it right after the vessel, or never when there is none, as in a sandbox.</summary>
        private static readonly TimeSpan PatienceForThePrice = TimeSpan.FromSeconds(2);
        /// <summary>Later than this a launch has failed, and what came was something else.</summary>
        private static readonly TimeSpan Longest = TimeSpan.FromMinutes(1);

        private class Launch
        {
            public readonly Stopwatch SinceFirstPiece = new Stopwatch(), SinceVessel = new Stopwatch();
            public bool IsPaid, HasVessel;
            private bool _wasDone;

            public bool HasBegun => SinceFirstPiece.IsRunning;
            /// <summary>It stays so, although other vessels arrive later.</summary>
            public bool IsDone => _wasDone |= SinceVessel.IsRunning && (IsPaid || SinceVessel.Elapsed > PatienceForThePrice) && !VesselDataUpdater.IsBusy;
            public bool IsHalf => HasBegun && !IsDone && SinceFirstPiece.Elapsed < Longest;
        }

        /// <summary>The last launch of each player who is in the game</summary>
        private static readonly ConcurrentDictionary<string, Launch> Launches = new ConcurrentDictionary<string, Launch>();

        /// <summary>The game of this player starts to load the flight.</summary>
        public static void Announce(string player) => Launches[player] = new Launch();

        public static void Forget(string player) => Launches.TryRemove(player, out _);

        /// <summary>Something of this player is about to change that a launch changes, too. To be called before that is stored.</summary>
        public static void PieceComes(string player)
        {
            if (Launches.TryGetValue(player, out var launch)) launch.SinceFirstPiece.Start();
        }

        /// <summary>As <see cref="PieceComes"/>, for a vessel that the server does not have yet</summary>
        public static void VesselComes(string player)
        {
            if (Launches.TryGetValue(player, out var launch)) launch.HasVessel = true;
            PieceComes(player);
        }

        /// <summary>Whose launch the game refused plays on with another vessel. Then nothing more of that launch comes.</summary>
        public static void FliesOldVessel(string player)
        {
            if (Launches.TryGetValue(player, out var launch) && !launch.HasVessel) Forget(player);
        }

        public static void VesselIsThere(string player)
        {
            if (!Launches.TryGetValue(player, out var launch)) return;
            launch.SinceVessel.Start();
            // This economy takes the price together with the vessel, and pays back what has no vessel when the server starts.
            if (AgencyEconomyStore.ToolingEnabled) launch.IsPaid = true;
        }

        public static void PriceIsPaid(string player)
        {
            if (Launches.TryGetValue(player, out var launch)) launch.IsPaid = true;
        }

        public static bool IsLoading(string player) => Launches.TryGetValue(player, out var launch) && !launch.IsDone;

        /// <summary>Whether what is saved now has nothing of this launch and no other half one</summary>
        public static bool IsBefore(string launching) => Launches.All(l => !(l.Key == launching ? l.Value.HasBegun : l.Value.IsHalf));

        /// <summary>Until no launch is half done, or not much longer than that takes.</summary>
        /// <param name="launching">A player who needs a save from before the own launch, or null</param>
        public static void Wait(string launching = null)
        {
            var waited = Stopwatch.StartNew();
            while (waited.Elapsed < Patience && Launches.Any(l => l.Key != launching && l.Value.IsHalf) &&
                   !(launching != null && Launches.TryGetValue(launching, out var own) && own.HasBegun)) Thread.Sleep(20);
        }
    }
}
