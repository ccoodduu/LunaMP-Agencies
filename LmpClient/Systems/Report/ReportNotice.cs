using LmpClient.Systems.Chat;
using LmpClient.Utilities;
using LmpCommon.Enums;
using System;
using System.Collections.Concurrent;
using System.IO;
using UnityEngine;

namespace LmpClient.Systems.Report
{
    /// <summary>
    /// Tells the player what this game adds to the report of another one. KSP drops every message while a scene loads, and the visible ones when it
    /// begins to load. So this one comes back until it was there long enough, and a line in the chat stays.
    /// </summary>
    public class ReportNotice
    {
        private const float Seconds = 20;

        private readonly ConcurrentQueue<string> _waiting = new ConcurrentQueue<string>();
        private string _text;
        private float _secondsLeft;
        private bool _isInChat;
        private ScreenMessage _shown;

        private static string Untold => CommonUtil.CombinePaths(GameLog.Folder, "untold.txt");

        /// <summary>
        /// From any thread
        /// </summary>
        /// <param name="later">What the next start says when this game ends before anybody could read the text, for example because it hangs</param>
        public void Tell(string text, string later = "")
        {
            _waiting.Enqueue(text);
            if (later == "" || GameLog.Session == null) return;
            try
            {
                File.AppendAllText(Untold, later + "\n");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                LunaLog.LogWarning($"[LMP]: The next start cannot tell of this report: {e.Message}");
            }
        }

        /// <summary>
        /// What nobody could read before the game ended the last time
        /// </summary>
        public void TellTheRest()
        {
            if (GameLog.Session == null || !File.Exists(Untold)) return;
            foreach (var text in File.ReadAllLines(Untold)) _waiting.Enqueue(text);
        }

        public void EveryFrame()
        {
            if (_text == null)
            {
                if (!_waiting.TryDequeue(out _text)) return;
                _secondsLeft = Seconds;
                _isInChat = false;
            }

            if (!_isInChat && ChatSystem.Singleton.Enabled)
            {
                ChatSystem.Singleton.Note(_text);
                _isInChat = true;
            }

            if (_secondsLeft > 1)
            {
                // A long frame is one in which nobody could read.
                if (_shown != null && ScreenMessages.Instance != null && ScreenMessages.Instance.ActiveMessages.Contains(_shown)) _secondsLeft -= Mathf.Min(Time.unscaledDeltaTime, 0.2f);
                else _shown = ScreenMessages.PostScreenMessage(_text, _secondsLeft, ScreenMessageStyle.UPPER_CENTER, Color.green);
                return;
            }

            if (!_isInChat && MainSystem.NetworkState > ClientState.Disconnected) return;
            _text = null;
            if (_waiting.IsEmpty && GameLog.Session != null) File.Delete(Untold);
        }
    }
}
