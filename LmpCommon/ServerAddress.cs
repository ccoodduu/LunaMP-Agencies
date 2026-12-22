using System;

namespace LmpCommon
{
    /// <summary>
    /// Server address given on the command line as lmp://host or lmp://host:port
    /// </summary>
    public static class ServerAddress
    {
        public const int DefaultPort = 8800;
        private const string Scheme = "lmp";

        public static bool TryParse(string text, out string host, out int port)
        {
            host = null;
            port = DefaultPort;
            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Scheme || uri.Host.Length == 0)
                return false;

            host = uri.DnsSafeHost;
            if (uri.Port != -1)
                port = uri.Port;
            return true;
        }
    }
}
