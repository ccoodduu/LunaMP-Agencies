using LmpClient.Utilities;
using LmpCommon.Report;
using System;
using System.IO;
using UnityEngine;

namespace LmpClient.Systems.Report
{
    /// <summary>
    /// Keeps the log of this session and of the last one, because KSP keeps none, see <see cref="SessionLog"/>
    /// </summary>
    public static class GameLog
    {
        /// <summary>
        /// Null when the files cannot be written, for example because the same KSP runs twice
        /// </summary>
        public static SessionLog Session { get; private set; }

        /// <summary>
        /// What Unity writes, which knows more about a crash than KSP
        /// </summary>
        public static string UnityLog { get; private set; }

        public static string Folder => CommonUtil.CombinePaths(MainSystem.KspPath, "Logs", "LMP");

        /// <summary>
        /// As early as possible, from the Unity thread
        /// </summary>
        public static void Begin()
        {
            UnityLog = Application.consoleLogPath;
            try
            {
                var log = new SessionLog(Folder);
                log.Start(LogEnd.Read(CommonUtil.CombinePaths(MainSystem.KspPath, "KSP.log"), 1 << 20));
                Session = log;
                Application.logMessageReceivedThreaded += Remember;
                if (log.LastEndedBadly) LunaLog.Log($"[LMP]: The session of {log.LastBegan} did not end properly");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                LunaLog.LogWarning($"[LMP]: The log of this session cannot be kept: {e.Message}");
            }
        }

        private static void Remember(string text, string trace, LogType type)
        {
            var isFault = type == LogType.Error || type == LogType.Exception;
            Session.Write(KindOf(type), text, isFault ? trace : "");
        }

        private static string KindOf(LogType type)
        {
            switch (type)
            {
                case LogType.Error: return "ERR";
                case LogType.Exception: return "EXC";
                case LogType.Warning: return "WRN";
                case LogType.Assert: return "ASR";
                default: return "LOG";
            }
        }

        public static void EndsWell()
        {
            try
            {
                Session?.EndsWell();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                LunaLog.LogWarning($"[LMP]: The next start will take this one for a crash: {e.Message}");
            }
        }
    }
}
