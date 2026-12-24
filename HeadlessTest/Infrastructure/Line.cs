using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest.Infrastructure;

/// <summary>
/// Stands between one bot and the server and passes everything on, until it is cut. Then it is as if the game had crashed: no goodbye, and
/// nobody answers.
/// </summary>
internal sealed class Line : IDisposable
{
    private const int UdpAndIp = 28;

    private readonly UdpClient _botSide = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly UdpClient _serverSide = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly TaskCompletionSource<IPEndPoint> _bot = new();
    private volatile bool _cut;
    private int _toServer, _toBot;

    public Line(int serverPort)
    {
        _serverSide.Connect(IPAddress.Loopback, serverPort);
        _ = PassOnAsync(_botSide, async packet =>
        {
            _bot.TrySetResult(packet.RemoteEndPoint);
            Interlocked.Add(ref _toServer, packet.Buffer.Length + UdpAndIp);
            await _serverSide.SendAsync(packet.Buffer);
        });
        _ = PassOnAsync(_serverSide, async packet =>
        {
            Interlocked.Add(ref _toBot, packet.Buffer.Length + UdpAndIp);
            await _botSide.SendAsync(packet.Buffer, await _bot.Task);
        });
    }

    public int Port => ((IPEndPoint)_botSide.Client.LocalEndPoint!).Port;
    public void Cut() => _cut = true;

    /// <summary>Everything that a real line has to carry, with the headers of UDP and IPv4</summary>
    public (int ToServer, int ToBot) Bytes => (_toServer, _toBot);

    private async Task PassOnAsync(UdpClient from, Func<UdpReceiveResult, Task> send)
    {
        try
        {
            while (true)
            {
                var packet = await from.ReceiveAsync();
                if (!_cut) await send(packet);
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or SocketException) { }
    }

    public void Dispose()
    {
        _botSide.Dispose();
        _serverSide.Dispose();
    }
}
