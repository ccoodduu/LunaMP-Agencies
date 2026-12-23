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
        await using var player = new BotClient("Two Words", "words-" + Guid.NewGuid().ToString("N"));
        await using var other = new BotClient("Other", "other-" + Guid.NewGuid().ToString("N"));
        await player.ConnectAsync(server.Port, token);
        await other.ConnectAsync(server.Port, token);
        var file = Path.Combine(server.Root, "Config", "LMPModControl.xml");
        var before = await File.ReadAllTextAsync(file, token);

        other.SendMods(Mods("SomebodyElse"));
        await server.SendCommandAsync("/requiremods Two Words -Third", token);
        await player.WaitForAsync<ModsRequestSnapshot>(_ => true, token);
        other.SendMods(Mods("SomebodyElse"));
        player.SendMods(Mods("Tanks", "Third"));
        while (await File.ReadAllTextAsync(file, token) == before) await Task.Delay(50, token);

        while (!server.LogTail.Contains("Not checked until they join again: Other")) await Task.Delay(50, token);
        var control = LunaXmlSerializer.ReadXmlFromPath<ModControlStructure>(file);
        CollectionAssert.AreEqual(new[] { "Tanks/Tanks.dll" }, control.MandatoryPlugins.Select(p => p.FilePath).ToArray());
        CollectionAssert.AreEqual(new[] { "partOfTanks" }, control.MandatoryParts.Select(p => p.PartName).ToArray());
        CollectionAssert.AreEqual(new[] { "Third/Third.dll" }, control.OptionalPlugins.Select(p => p.FilePath).ToArray());
        Assert.AreEqual(before, await File.ReadAllTextAsync(file + ".bak", token));
        Assert.IsTrue(LunaXmlSerializer.ReadXmlFromPath<GeneralSettingsDefinition>(Path.Combine(server.Root, "Config", "GeneralSettings.xml")).ModControl);
        server.ThrowIfExited();
    }

    private static string Mods(params string[] names)
    {
        var mods = new ModControlStructure();
        mods.MandatoryPlugins.AddRange(names.Select(name => new DllFile { FilePath = $"{name}/{name}.dll", Sha = "sha", Text = name }));
        mods.MandatoryParts.AddRange(names.Select(name => new MandatoryPart { PartName = "partOf" + name, Text = name }));
        return LunaXmlSerializer.SerializeToXml(mods);
    }
}
