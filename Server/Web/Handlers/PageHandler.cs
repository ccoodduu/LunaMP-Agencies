using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System;
using uhttpsharp;

namespace Server.Web.Handlers
{
    /// <summary>
    /// The page and its two files, which are inside Server.dll.
    /// </summary>
    public class PageHandler : IHttpRequestHandler
    {
        private readonly string _contentType;
        private readonly byte[] _content;

        public PageHandler(string file, string contentType)
        {
            _contentType = contentType;
            using var resource = typeof(PageHandler).Assembly.GetManifestResourceStream($"Server.Web.Page.{file}")
                                 ?? throw new FileNotFoundException("Missing in Server.dll", file);
            using var copy = new MemoryStream();
            resource.CopyTo(copy);
            _content = copy.ToArray();
        }

        public Task Handle(IHttpContext context, Func<Task> next)
        {
            context.Response = WebResponse.Create(HttpResponseCode.Ok, _contentType, _content);
            return Task.CompletedTask;
        }
    }

    public static class WebResponse
    {
        /// <summary>
        /// The browser may only run the files of this server, may not show the page inside another one, and keeps nothing.
        /// </summary>
        public static IHttpResponse Create(HttpResponseCode code, string contentType, byte[] content, params KeyValuePair<string, string>[] headers)
        {
            var all = new List<KeyValuePair<string, string>>(headers)
            {
                new("Content-Security-Policy", "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; img-src 'self' data:; " +
                                               "base-uri 'none'; form-action 'none'; frame-ancestors 'none'"),
                new("X-Content-Type-Options", "nosniff"),
                new("Referrer-Policy", "no-referrer"),
                new("Cache-Control", "no-store"),
            };
            // The web server ends most connections anyway, but would only say so with "false".
            return new HttpResponse(code, contentType + "; charset=utf-8", new MemoryStream(content), false, all);
        }
    }
}
