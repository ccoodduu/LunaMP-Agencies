using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Server.Log;
using Server.Web.Structures;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using uhttpsharp;
using uhttpsharp.Headers;

namespace Server.Web.Handlers
{
    /// <summary>
    /// /api/state for everybody, /api/login, and the actions of a logged-in host.
    /// </summary>
    public class ApiHandler : IHttpRequestHandler
    {
        private const string Cookie = "lmp_host";

        public Task Handle(IHttpContext context, Func<Task> next)
        {
            context.Response = Answer(context);
            return Task.CompletedTask;
        }

        private static IHttpResponse Answer(IHttpContext context)
        {
            var request = context.Request;
            var action = request.RequestParameters.Length == 2 ? request.RequestParameters[1] : "";
            context.Cookies.TryGetByName(Cookie, out var session);
            var host = WebServer.Login.IsLoggedIn(session);

            if (action == "state" && request.Method == HttpMethods.Get)
                return WebResponse.Create(HttpResponseCode.Ok, "application/json", Encoding.UTF8.GetBytes(WebsiteState.Get(host)));
            if (request.Method != HttpMethods.Post) return Reply(HttpResponseCode.MethodNotAllowed, "Not possible");
            if (!FromOurPage(request)) return Reply(HttpResponseCode.Forbidden, "This request comes from another website");

            try
            {
                var body = JObject.Parse(Encoding.UTF8.GetString(request.Post.Raw));
                if (action == "login") return Login(((IPEndPoint)context.RemoteEndPoint).Address, (string)body["password"]);
                if (!host) return Reply(HttpResponseCode.Unauthorized, "Log in first");
                if (action == "logout")
                {
                    WebServer.Login.Logout(session);
                    return Reply(HttpResponseCode.Ok, "Logged out", SessionCookie("", 0));
                }

                if (!HostActions.All.TryGetValue(action, out var run)) return Reply(HttpResponseCode.NotFound, "Unknown action");
                LunaLog.Normal($"Website: the host uses '{action}'");
                var answer = run(body);
                WebsiteState.Forget();
                return Reply(HttpResponseCode.Ok, answer);
            }
            catch (JsonException)
            {
                return Reply(HttpResponseCode.BadRequest, "Not JSON");
            }
            catch (ArgumentException e)
            {
                return Reply(HttpResponseCode.BadRequest, e.Message);
            }
        }

        private static IHttpResponse Login(IPAddress address, string password)
        {
            switch (WebServer.Login.TryLogin(address, password, out var session))
            {
                case LoginResult.Ok:
                    LunaLog.Normal($"Website: the host logged in from {address}");
                    return Reply(HttpResponseCode.Ok, "Logged in", SessionCookie(session, (int)HostLogin.SessionTime.TotalSeconds));
                case LoginResult.WrongPassword:
                    LunaLog.Warning($"Website: wrong admin password from {address}");
                    return Reply(HttpResponseCode.Unauthorized, "Wrong password");
                case LoginResult.TooManyTries:
                    return Reply(HttpResponseCode.TooManyRequests, $"Too many tries. Wait {HostLogin.TryWindow.TotalMinutes} minutes");
                default:
                    return Reply(HttpResponseCode.Forbidden, $"Set an AdminPassword of at least {HostLogin.MinimumPasswordLength} characters in Config/GeneralSettings.xml first");
            }
        }

        /// <summary>
        /// Another website can make the host's browser send a request here. It cannot send JSON without asking first, which we never
        /// allow, and the browser tells where the request comes from.
        /// </summary>
        private static bool FromOurPage(IHttpRequest request)
        {
            if (!request.Headers.TryGetByName("Content-Type", out var type) || !type.StartsWith("application/json", StringComparison.OrdinalIgnoreCase)) return false;
            if (!request.Headers.TryGetByName("Origin", out var origin)) return true;
            return request.Headers.TryGetByName("Host", out var host) && Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                   && string.Equals(uri.Authority, host, StringComparison.OrdinalIgnoreCase);
        }

        private static KeyValuePair<string, string> SessionCookie(string session, int seconds)
            => new("Set-Cookie", $"{Cookie}={session}; Path=/; Max-Age={seconds}; HttpOnly; SameSite=Strict");

        private static IHttpResponse Reply(HttpResponseCode code, string message, params KeyValuePair<string, string>[] headers)
            => WebResponse.Create(code, "application/json", Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { message })), headers);
    }
}
