using LmpCommon;
using Server.Events;
using Server.Log;
using Server.Settings.Structures;
using Server.Web.Handlers;
using Server.Web.Structures;
using System;
using System.Net;
using System.Net.Sockets;
using uhttpsharp;
using uhttpsharp.Handlers;
using uhttpsharp.Handlers.Compression;
using uhttpsharp.Listeners;
using uhttpsharp.RequestProviders;

namespace Server.Web
{
    /// <summary>
    /// The website of the server at http://localhost:8900: a page for everybody, actions for the host who knows the admin password,
    /// and the information in JSON format for other programs at /json
    /// </summary>
    public static class WebServer
    {
        private static readonly HttpServer Server = new HttpServer(new HttpRequestProvider());
        public static readonly HostLogin Login = new HostLogin(() => GeneralSettings.SettingsStore.AdminPassword, () => DateTime.UtcNow);

        static WebServer() => ExitEvent.ServerClosing += StopWebServer;

        /// <summary>
        /// Starts the web server
        /// </summary>
        public static void StartWebServer()
        {
            if (WebsiteSettings.SettingsStore.EnableWebsite)
            {
                try
                {
                    if (!LunaNetUtils.IsTcpPortInUse(WebsiteSettings.SettingsStore.Port))
                    {
                        if (!IPAddress.TryParse(WebsiteSettings.SettingsStore.ListenAddress, out var listenAddress))
                        {
                            // Files from before the website could act have an empty address, and nobody chose to show it to others.
                            listenAddress = IPAddress.Loopback;
                        }

                        var listener = new TcpListener(listenAddress, WebsiteSettings.SettingsStore.Port);
                        // Listen on dual-stack for the unspecified address in IPv6 format ([::]).
                        if (listenAddress.Equals(IPAddress.IPv6Any))
                        {
                            listener.Server.DualMode = true;
                        }

                        Server.Use(new TcpListenerAdapter(listener));
                        Server.Use(new ExceptionHandler());
                        Server.Use(new HostNameHandler());
                        Server.Use(new CompressionHandler(DeflateCompressor.Default, GZipCompressor.Default));
                        Server.Use(new HttpRouter()
                            .With(string.Empty, new PageHandler("page.html", "text/html"))
                            .With("page.css", new PageHandler("page.css", "text/css"))
                            .With("page.js", new PageHandler("page.js", "text/javascript"))
                            .With("api", new ApiHandler())
                            .With("json", new RestHandler<ServerInformation>(new ServerInformationRestController(), JsonResponseProvider.Default)));
                        Server.Use((context, next) => throw new HttpException(HttpResponseCode.NotFound, "There is no such page"));
                        Server.Start();

                        LunaLog.Normal($"Website: http://{(IPAddress.IsLoopback(listenAddress) ? "localhost" : listenAddress)}:{WebsiteSettings.SettingsStore.Port}");
                        if (!Login.Possible)
                            LunaLog.Normal($"Website: only for looking. To act there, set an AdminPassword of at least {HostLogin.MinimumPasswordLength} characters");
                        if (!IPAddress.IsLoopback(listenAddress))
                            LunaLog.Warning("Website: other computers can open it, and what you type there, passwords too, is not encrypted. See docs/WEBSITE.md");
                    }
                    else
                    {
                        LunaLog.Error("Could not start web server. Port is already in use.");
                        LunaLog.Info("You can change the web server settings inside 'Config/WebsiteSettings.xml'");
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Could not start web server. Details: {e}");
                }
            }
        }

        /// <summary>
        /// Starts the web server
        /// </summary>
        public static void StopWebServer()
        {
            if (WebsiteSettings.SettingsStore.EnableWebsite)
            {
                try
                {
                    Server.Dispose();
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Could not stop web server." + Environment.NewLine + $"Details: {e}");
                }
            }
        }
    }
}
