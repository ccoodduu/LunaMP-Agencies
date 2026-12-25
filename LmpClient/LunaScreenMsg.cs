using System;
using System.Collections.Concurrent;
using System.Linq;
using KSP.UI.Screens;
using UnityEngine;

namespace LmpClient
{
    /// <summary>
    /// Use this class to post screen messages in a thread safety way. You can call PostScreenMessage from any thread without worrying about unity
    /// </summary>
    public class LunaScreenMsg
    {

        #region Fields & properties

        private static readonly ConcurrentQueue<ScreenMessage> Queue = new ConcurrentQueue<ScreenMessage>();

        /// <summary>A shorter one is over before the scene is there</summary>
        private const float LongEnoughToWait = 3;
        private const int MostThatWait = 4;

        #endregion

        #region Posting msg

        /// <summary>
        /// Posts a message in the screen
        /// </summary>
        public static ScreenMessage PostScreenMessage(string text, float durationInSeconds, ScreenMessageStyle location)
        {
            return PostScreenMessage(text, durationInSeconds, location, Color.green);
        }

        /// <summary>
        /// Posts a message in the screen
        /// </summary>
        public static ScreenMessage PostScreenMessage(string text, float durationInSeconds, ScreenMessageStyle location, Color color)
        {
            if (MainSystem.IsUnityThread)
            {
                var message = ScreenMessages.PostScreenMessage(text, durationInSeconds, location, color);
                // KSP forgets what somebody says while a scene loads.
                if (message != null || durationInSeconds < LongEnoughToWait || Queue.Count >= MostThatWait || Queue.Any(m => m.message == text)) return message;
            }

            Queue.Enqueue(CreateMessage(text, durationInSeconds, location, color));

            return null;
        }

        #endregion

        private static ScreenMessage CreateMessage(string text, float durationInSeconds, ScreenMessageStyle location, Color color)
        {
            return new ScreenMessage(text, durationInSeconds, location)
            {
                color = color
            };
        }

        /// <summary>
        /// What still waits belongs to the server that the player has left
        /// </summary>
        public static void ForgetWaiting()
        {
            while (Queue.TryDequeue(out _)) { }
        }

        #region Process

        /// <summary>
        /// Call this method FROM the unity thread so it reads all the queued screen messages and prints them
        /// </summary>
        public static void ProcessScreenMessages()
        {
            if (!MainSystem.IsUnityThread)
            {
                throw new Exception("Cannot call ProcessScreenMessages from another thread that is not the Unity thread");
            }

            while (Queue.TryPeek(out var entry) && ScreenMessages.PostScreenMessage(entry.message, entry.duration, entry.style, entry.color) != null)
            {
                Queue.TryDequeue(out _);
            }
        }

        #endregion
    }
}
