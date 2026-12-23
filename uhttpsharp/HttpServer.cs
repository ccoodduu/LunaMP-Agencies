/*
 * Copyright (C) 2011 uhttpsharp project - http://github.com/raistlinthewiz/uhttpsharp
 *
 * This library is free software; you can redistribute it and/or
 * modify it under the terms of the GNU Lesser General Public
 * License as published by the Free Software Foundation; either
 * version 2.1 of the License, or (at your option) any later version.

 * This library is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
 * Lesser General Public License for more details.

 * You should have received a copy of the GNU Lesser General Public
 * License along with this library; if not, write to the Free Software
 * Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301  USA
 */

using log4net;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using uhttpsharp.Listeners;
using uhttpsharp.RequestProviders;

namespace uhttpsharp
{
    public sealed class HttpServer : IDisposable
    {
        private static readonly ILog Logger = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>
        /// Far more than the visitors of a game server need. Whoever opens more can only keep others from the website, not from the game.
        /// </summary>
        private const int MaxConnections = 100;

        private bool _isActive;
        private int _connections;

        private readonly IList<IHttpRequestHandler> _handlers = new List<IHttpRequestHandler>();
        private readonly IList<IHttpListener> _listeners = new List<IHttpListener>();
        private readonly IHttpRequestProvider _requestProvider;


        public HttpServer(IHttpRequestProvider requestProvider)
        {
            _requestProvider = requestProvider;
        }

        public void Use(IHttpRequestHandler handler)
        {
            _handlers.Add(handler);
        }

        public void Use(IHttpListener listener)
        {
            _listeners.Add(listener);
        }

        public void Start()
        {
            _isActive = true;

            foreach (var listener in _listeners)
            {
                IHttpListener tempListener = listener;

                Task.Factory.StartNew(() => ListenAsync(tempListener));
            }

            Logger.InfoFormat("Embedded uhttpserver started.");
        }

        private async Task ListenAsync(IHttpListener listener)
        {
            var aggregatedHandler = _handlers.Aggregate();

            while (_isActive)
            {
                try
                {
                    var client = await listener.GetClient().ConfigureAwait(false);
                    if (Interlocked.Increment(ref _connections) > MaxConnections)
                    {
                        client.Close();
                        Interlocked.Decrement(ref _connections);
                        continue;
                    }

                    try
                    {
                        new HttpClientHandler(client, aggregatedHandler, _requestProvider, () => Interlocked.Decrement(ref _connections));
                    }
                    catch
                    {
                        Interlocked.Decrement(ref _connections);
                        throw;
                    }
                }
                catch (Exception e)
                {
                    Logger.Warn("Error while getting client", e);
                }
            }

            Logger.InfoFormat("Embedded uhttpserver stopped.");
        }

        public void Dispose()
        {
            _isActive = false;
        }
    }
}