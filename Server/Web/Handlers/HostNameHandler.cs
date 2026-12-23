using Server.Settings.Structures;
using System;
using System.Threading.Tasks;
using uhttpsharp;
using uhttpsharp.Headers;

namespace Server.Web.Handlers
{
    /// <summary>
    /// The owner of another website can let its name point to this computer. A browser then takes that website and ours for the same one and
    /// lets it read and send everything here. So the browser must have asked for a name that is ours, or for an address, which cannot be faked.
    /// </summary>
    public class HostNameHandler : IHttpRequestHandler
    {
        public Task Handle(IHttpContext context, Func<Task> next)
        {
            context.Request.Headers.TryGetByName("Host", out var host);
            if (!IsOurs(host, WebsiteSettings.SettingsStore.PublicName))
                throw new HttpException(HttpResponseCode.Forbidden, "The page does not know this name. Open it by its address, or set PublicName in WebsiteSettings.xml.");
            return next();
        }

        public static bool IsOurs(string host, string publicName)
        {
            if (!Uri.TryCreate("http://" + host, UriKind.Absolute, out var uri) || uri.Authority != host?.ToLowerInvariant()) return false;
            return uri.HostNameType == UriHostNameType.IPv4 || uri.HostNameType == UriHostNameType.IPv6 || uri.Host == "localhost" ||
                   !string.IsNullOrWhiteSpace(publicName) && string.Equals(uri.Host, publicName.Trim(), StringComparison.OrdinalIgnoreCase);
        }
    }
}
