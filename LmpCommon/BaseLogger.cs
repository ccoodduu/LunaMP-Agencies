using LmpCommon.Enums;
using System;
using System.IO;

namespace LmpCommon
{
    public class BaseLogger
    {
        protected virtual LogLevels LogLevel => LogLevels.Debug;
        protected virtual bool UseUtcTime => false;

        protected virtual void AfterPrint(string line)
        {
            //Implement your own after logging code
        }

        #region Private methods

        private void WriteLog(LogLevels level, string type, string message, ConsoleColor color, ConsoleColor? background = null)
        {
            if (level <= LogLevel)
            {
                var output = UseUtcTime ? $"[{DateTime.UtcNow:HH:mm:ss}][{type}]: {message}" : $"[{DateTime.Now:HH:mm:ss}][{type}]: {message}";
                try
                {
                    if (background != null) Console.BackgroundColor = background.Value;
                    Console.ForegroundColor = color;
                    Console.WriteLine(output);
                    Console.ResetColor();
                }
                catch (IOException)
                {
                    // Somebody closed the terminal. The program still has to end in an orderly way, and the file still gets the line.
                }
                AfterPrint(output);
            }
        }

        #endregion

        #region Public methods

        public void NetworkVerboseDebug(string message)
        {
            WriteLog(LogLevels.VerboseNetworkDebug, "VerboseNetwork", message, ConsoleColor.Blue, ConsoleColor.DarkBlue);
        }

        public void NetworkDebug(string message)
        {
            WriteLog(LogLevels.NetworkDebug, "NetworkDebug", message, ConsoleColor.Cyan, ConsoleColor.DarkBlue);
        }

        public void Debug(string message)
        {
            WriteLog(LogLevels.Debug, "Debug", message, ConsoleColor.Green);
        }

        public void Warning(string message)
        {
            WriteLog(LogLevels.Normal, "Warning", message, ConsoleColor.Yellow);
        }

        public void Info(string message)
        {
            WriteLog(LogLevels.Normal, "Info", message, ConsoleColor.White);
        }

        public void Normal(string message)
        {
            WriteLog(LogLevels.Normal, "LMP", message, ConsoleColor.Gray);
        }

        public void Error(string message)
        {
            WriteLog(LogLevels.Normal, "Error", message, ConsoleColor.Red);
        }

        public void Fatal(string message)
        {
            WriteLog(LogLevels.Normal, "Fatal", message, ConsoleColor.Red, ConsoleColor.Yellow);
        }

        public void ChatMessage(string message)
        {
            WriteLog(LogLevels.Normal, "Chat", message, ConsoleColor.Cyan);
        }

        #endregion
    }
}
