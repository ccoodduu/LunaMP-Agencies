using LmpCommon.Time;
using Server.Context;
using Server.Log;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Server.System
{
    public static class TimeSystem
    {
        private static string StartTimeFile { get; } = Path.Combine(ServerContext.UniverseDirectory, "StartTime.txt");

        public static void Reset()
        {
            LoadSavedStartTime();
        }

        public static void BackupStartTime()
        {
            var content = $"#Incorrectly editing this file will cause weirdness. If there is any errors, the universe time will be reset.{Environment.NewLine}";
            content += $"#This file can only be edited if the server is stopped.{Environment.NewLine}";
            content += $"#It must always contain ONLY 1 line which will have the date and time when the server started in UTC{Environment.NewLine}";

            content += $"{TimeContext.StartTime:s}";

            FileHandler.WriteToFile(StartTimeFile, content);
        }

        /// <summary>The time of the players who are the furthest</summary>
        public static double UniversalTime => ServerSeconds + WarpContext.LatestSubspace.Time;

        private static double ServerSeconds => TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - TimeContext.StartTime.Ticks);

        /// <summary>
        /// The start time has a resolution of one second in its file, so the rest goes into the time difference of the subspace.
        /// </summary>
        public static void SetUniversalTime(double time)
        {
            LunaNetworkTime.WaitForFirstAnswer(TimeSpan.FromSeconds(2));
            var now = LunaNetworkTime.UtcNow;
            TimeContext.StartTime = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond);
            WarpContext.LatestSubspace.Time = time - ServerSeconds;
            SharedClockSystem.Reset();
            BackupStartTime();
            WarpSystem.BackupSubspaces();
        }

        internal static bool HasSavedTime => FileHandler.FileExists(StartTimeFile);

        /// <summary>The time at which the server would go on with its files as they are</summary>
        internal static double SavedUniversalTime() => TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - GetStoredStartTimeFromFile().Ticks) + WarpSystem.SavedDifference();

        #region Private methods

        private static void LoadSavedStartTime()
        {
            if (FileHandler.FileExists(StartTimeFile))
            {
                TimeContext.StartTime = GetStoredStartTimeFromFile();
            }
            else
            {
                LunaLog.Debug("Creating new start time file");
                TimeContext.StartTime = LunaNetworkTime.UtcNow;
            }
        }

        private static DateTime GetStoredStartTimeFromFile()
        {
            var startTimeLine = FileHandler.ReadFileLines(StartTimeFile)
                .Select(l => l.Trim()).Where(l => !string.IsNullOrEmpty(l) && !l.StartsWith("#")).SingleOrDefault();

            if (startTimeLine == null || !DateTime.TryParseExact(startTimeLine, "s", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var startTime))
            {
                LunaLog.Error("Incorrect StartTime.txt file!");
                return LunaNetworkTime.UtcNow;
            }

            return startTime;
        }

        #endregion

    }
}
