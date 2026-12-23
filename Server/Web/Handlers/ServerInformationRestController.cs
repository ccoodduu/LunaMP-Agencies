using Server.Web.Structures;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using uhttpsharp;
using uhttpsharp.Handlers;

namespace Server.Web.Handlers
{
    public class ServerInformationRestController : IRestController<ServerInformation>
    {
        public Task<IEnumerable<ServerInformation>> Get(IHttpRequest request)
        {
            return Task.FromResult(new[] { Current() }.AsEnumerable());
        }

        public Task<ServerInformation> GetItem(IHttpRequest request)
        {
            return Task.FromResult(Current());
        }

        private static ServerInformation Current()
        {
            var information = new ServerInformation();
            information.Refresh();
            return information;
        }

        public Task<ServerInformation> Create(IHttpRequest request)
        {
            throw new HttpException(HttpResponseCode.MethodNotAllowed, "The method is not allowed");
        }
        public Task<ServerInformation> Upsert(IHttpRequest request)
        {
            throw new HttpException(HttpResponseCode.MethodNotAllowed, "The method is not allowed");
        }
        public Task<ServerInformation> Delete(IHttpRequest request)
        {
            throw new HttpException(HttpResponseCode.MethodNotAllowed, "The method is not allowed");
        }
    }
}
