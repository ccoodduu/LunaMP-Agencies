using HeadlessTest.Infrastructure;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// How much work a server has with several players and many vessels, and whether its memory grows. Linux only.
//
//     dotnet run -c Release --project tools/serverload -- <folder of Server.dll> [players] [vessels] [parts] [minutes]
//
// Every bot flies a vessel of its own near the others, so it sends 20 positions a second as the game does, and what the server passes on
// goes to all others. Every 30 s it sends the whole vessel.
internal static class Program
{
    private static readonly TimeSpan Report = TimeSpan.FromSeconds(30);

    private static async Task Main(string[] args)
    {
        var runtime = args[0];
        int Number(int index, int normal) => args.Length > index ? int.Parse(args[index]) : normal;
        var players = Number(1, 8);
        var vessels = Number(2, 200);
        var parts = Number(3, 100);
        var end = DateTime.UtcNow.AddMinutes(Number(4, 10));

        var data = Path.Combine(Path.GetTempPath(), "LmpServerLoad_" + Guid.NewGuid().ToString("N"));
        var port = FreePort();
        Directory.CreateDirectory(Path.Combine(data, "Config"));
        Directory.CreateDirectory(Path.Combine(data, "Universe", "Vessels"));
        void Setting(string kind, string body) => File.WriteAllText(Path.Combine(data, "Config", kind + "Settings.xml"),
            $"<{kind}SettingsDefinition>{body}</{kind}SettingsDefinition>");
        Setting("Connection", $"<ListenAddress>127.0.0.1</ListenAddress><Port>{port}</Port><Upnp>false</Upnp>");
        Setting("MasterServer", "<RegisterWithMasterServer>false</RegisterWithMasterServer>");
        Setting("Website", "<EnableWebsite>false</EnableWebsite>");
        Setting("General", $"<GameMode>Career</GameMode><MaxPlayers>{players}</MaxPlayers><ModControl>false</ModControl><AutoDekessler>0</AutoDekessler><AutoNuke>0</AutoNuke>");
        for (var i = 0; i < vessels; i++)
        {
            var id = Guid.NewGuid();
            File.WriteAllText(Path.Combine(data, "Universe", "Vessels", id + ".txt"), Vessel(id, i, parts));
        }

        var start = new ProcessStartInfo("dotnet", $"\"{Path.Combine(runtime, "Server.dll")}\" --data-directory \"{data}\"")
            { RedirectStandardInput = true, RedirectStandardOutput = true, WorkingDirectory = runtime };
        using var server = Process.Start(start);
        try
        {
            var ready = new TaskCompletionSource<bool>();
            server.OutputDataReceived += (_, line) => { if (line.Data?.Contains("All systems up and running") == true) ready.TrySetResult(true); };
            server.BeginOutputReadLine();
            await ready.Task.WaitAsync(TimeSpan.FromMinutes(2));
            await Play(server, port, players, parts, end);
        }
        finally
        {
            server.Kill(true);
            server.WaitForExit();
            Directory.Delete(data, true);
        }
    }

    private static async Task Play(Process server, int port, int players, int parts, DateTime end)
    {
        Show(server, "nobody", await Work(server, TimeSpan.FromSeconds(10)));
        var watch = Stopwatch.StartNew();
        var bots = Enumerable.Range(0, players).Select(i => new BotClient("Bot" + i, "serverload-" + i)).ToList();
        var ships = bots.Select(_ => Guid.NewGuid()).ToList();
        for (var i = 0; i < players; i++)
        {
            await bots[i].ConnectAsync(port);
            bots[i].RequestVessels();
            bots[i].UploadVessel(ships[i], Vessel(ships[i], 1000 + i, parts));
            bots[i].AcquireControl(ships[i]);
        }

        Console.WriteLine($"{players} players joined in {watch.Elapsed.TotalSeconds:F1} s");
        using var stop = new CancellationTokenSource();
        var flights = bots.Select((bot, i) => Task.Run(() => Fly(bot, ships[i], 1000 + i, parts, stop.Token))).ToList();
        await Task.Delay(TimeSpan.FromSeconds(10));
        while (DateTime.UtcNow < end)
            Show(server, $"{DateTime.UtcNow:HH:mm:ss}, {players} play", await Work(server, Report));
        stop.Cancel();
        await Task.WhenAll(flights);
        foreach (var bot in bots) await bot.DisposeAsync();
        await Task.Delay(TimeSpan.FromSeconds(20));
        Show(server, "everybody left", await Work(server, TimeSpan.FromSeconds(10)));
    }

    private static async Task Fly(BotClient bot, Guid ship, int number, int parts, CancellationToken stop)
    {
        for (long step = 0; !stop.IsCancellationRequested; step++)
        {
            bot.SendPosition(ship, "Kerbin", 100_000 + step % 1000, 2200);
            if (step % 600 == 599) bot.UploadVessel(ship, Vessel(ship, number, parts));
            if (step % 100 == 0) bot.Forget();
            await Task.Delay(50, CancellationToken.None);
        }
    }

    /// <summary>The server runs below a process that watches it.</summary>
    private static List<Process> Processes(Process server)
    {
        var found = new List<int> { server.Id };
        for (var i = 0; i < found.Count; i++)
            foreach (var task in Directory.GetDirectories($"/proc/{found[i]}/task"))
                found.AddRange(File.ReadAllText(Path.Combine(task, "children")).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
        return found.Select(Process.GetProcessById).ToList();
    }

    private static async Task<double> Work(Process server, TimeSpan time)
    {
        TimeSpan Worked() => TimeSpan.FromTicks(Processes(server).Sum(p => p.TotalProcessorTime.Ticks));
        var (before, watch) = (Worked(), Stopwatch.StartNew());
        await Task.Delay(time);
        return (Worked() - before) / watch.Elapsed;
    }

    private static void Show(Process server, string when, double work) =>
        Console.WriteLine($"{when}: {work:P1} of a processor, {Processes(server).Sum(p => p.WorkingSet64) >> 20} MB, {Processes(server).Sum(p => p.Threads.Count)} threads");

    private static int FreePort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint).Port;
    }

    /// <summary>As large as a real one: about 60 lines for each part.</summary>
    private static string Vessel(Guid id, int number, int parts)
    {
        var text = new StringBuilder($"pid = {id:N}\npersistentId = {1_000_000 + number}\nname = Load {number}\ntype = Ship\nsit = ORBITING\nlanded = False\nsplashed = False\n" +
                                     $"met = 0\nlct = 0\nlat = 0\nlon = 0\nalt = 100000\nroot = 0\nref = {number * 1000}\nORBIT\n{{\nSMA = {700_000 + number * 100}\nECC = 0\nINC = 0\n" +
                                     "LPE = 0\nLAN = 0\nMNA = 0\nEPH = 0\nREF = 1\n}\n");
        for (var i = 0; i < parts; i++)
        {
            text.Append($"PART\n{{\nname = fuelTank\ncid = {i}\nuid = {number * 1000 + i}\nmid = {number}\nparent = {Math.Max(0, i - 1)}\nposition = 0,{i},0\nrotation = 0,0,0,1\n");
            for (var line = 0; line < 20; line++) text.Append($"field{line} = {line * i}\n");
            for (var module = 0; module < 3; module++) text.Append($"MODULE\n{{\nname = Module{module}\nisEnabled = True\nstagingEnabled = True\nEVENTS\n{{\n}}\nACTIONS\n{{\n}}\n}}\n");
            text.Append("RESOURCE\n{\nname = LiquidFuel\namount = 180\nmaxAmount = 180\nflowState = True\n}\n}\n");
        }
        return text.Append("ACTIONGROUPS\n{\nSAS = False, 0\n}\nDISCOVERY\n{\nstate = -1\n}\nFLIGHTPLAN\n{\n}\nCTRLSTATE\n{\npitch = 0\n}\nVESSELMODULES\n{\n}\n").ToString();
    }
}
