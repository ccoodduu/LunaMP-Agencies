using Server.Log;
using System;
using System.Linq;

namespace Server.Events
{
    /// <summary>
    /// Subscribe to this event if you want to do some functionality before closing
    /// </summary>
    public static class ExitEvent
    {
        public delegate void ExitHandler();

        public static event ExitHandler ServerClosing;

        /// <summary>
        /// A handler that throws does not stop the others: one of them saves the universe.
        /// </summary>
        public static void Exit()
        {
            foreach (var handler in ServerClosing?.GetInvocationList().Cast<ExitHandler>() ?? Enumerable.Empty<ExitHandler>())
            {
                try
                {
                    handler();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error while closing the server: {e}");
                }
            }
        }
    }
}
