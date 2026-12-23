using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.ModFile.Structure;
using LmpCommon.Xml;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Server.Settings.Definition;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// One command of the host makes the mods of a connected player the ones that everybody needs. Which mods these are is tested in
/// ModRequirementsTest, and what a player without them reads in the game test `same_mods`.
/// </summary>
[TestClass]
[DoNotParallelize]
public class RequireModsTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task TheModsOfAPlayerBecomeTheRulesOfTheServerAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var player = new BotClient("Player", "player-" + Guid.NewGuid().ToString("N"));
        await using var other = new BotClient("Other", "other-" + Guid.NewGuid().ToString("N"));
        await player.ConnectAsync(server.Port, token);
        await other.ConnectAsync(server.Port, token);
        var file = Path.Combine(server.Root, "Config", "LMPModControl.xml");
        var before = await File.ReadAllTextAsync(file, token);

        other.SendMods(Mods("SomebodyElse"));
        await server.SendCommandAsync("/requiremods Player -Third", token);
        await player.WaitForAsync<ModsRequestSnapshot>(_ => true, token);
        foreach (var bot in new[] { player, other }) bot.ArmExpectedDisconnect(reason => reason.Contains("which mods everybody needs", StringComparison.Ordinal));
        other.SendMods(Mods("SomebodyElse"));
        player.SendMods(Mods("Tanks", "Third"));
        await player.WaitForDisconnectAsync(token);
        await other.WaitForDisconnectAsync(token);

        var control = LunaXmlSerializer.ReadXmlFromPath<ModControlStructure>(file);
        CollectionAssert.AreEqual(new[] { "Tanks/Tanks.dll" }, control.MandatoryPlugins.Select(p => p.FilePath).ToArray());
        CollectionAssert.AreEqual(new[] { "partOfTanks" }, control.MandatoryParts.Select(p => p.PartName).ToArray());
        CollectionAssert.AreEqual(new[] { "Third/Third.dll" }, control.OptionalPlugins.Select(p => p.FilePath).ToArray());
        Assert.IsTrue(LunaXmlSerializer.ReadXmlFromPath<GeneralSettingsDefinition>(Path.Combine(server.Root, "Config", "GeneralSettings.xml")).ModControl);

        await player.ConnectAsync(server.Port, token);
        await server.SendCommandAsync("/requiremods Player -Third", token);
        await player.WaitForAsync<ModsRequestSnapshot>(_ => true, token);
        player.SendMods(Mods("Tanks", "Third"));
        while (server.LogTail.Split("To change that:").Length < 3) await Task.Delay(50, token);
        await Task.Delay(500, token);
        player.RequestKerbals();
        await player.WaitForAsync<KerbalRosterSnapshot>(_ => true, token);
        Assert.AreEqual(before, await File.ReadAllTextAsync(file + ".bak", token), "The file of the host is not lost when the command runs again");
        server.ThrowIfExited();
    }

    private static string Mods(params string[] names)
    {
        var mods = new ModControlStructure();
        mods.MandatoryPlugins.AddRange(names.Select(name => new DllFile { FilePath = $"{name}/{name}.dll", Sha = "sha", Text = name }));
        mods.MandatoryParts.AddRange(names.Select(name => new MandatoryPart { PartName = "partOf" + name, Mod = name }));
        return LunaXmlSerializer.SerializeToXml(mods);
    }
}
