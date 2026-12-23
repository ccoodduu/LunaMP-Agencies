using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// Several players build one craft. The server decides the order of the changes. See docs/design/shared-editor.md
/// </summary>
[TestClass]
[DoNotParallelize]
public class SharedEditorTest
{
    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task EveryBuilderGetsTheSameCraftInTheSameOrderAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.GameMode = GameMode.Sandbox);
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await using var eve = Bot("Eve");
        foreach (var bot in new[] { ann, bob, eve }) await bot.ConnectAsync(server.Port, token);
        var craft = Guid.NewGuid();

        ann.OpenCraft(craft, "Mun Lander", "pod");
        Assert.AreEqual(1, (await ann.WaitForAsync<SharedCraftSnapshot>(_ => true, token)).Number, "The author must know the number for the next change");
        var offered = await bob.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 1, token);
        Assert.AreEqual("Mun Lander", offered.Crafts[0].Name);
        CollectionAssert.AreEqual(new[] { "Ann" }, offered.Crafts[0].Players);

        bob.JoinCraft(craft);
        var joined = await bob.WaitForAsync<SharedCraftSnapshot>(_ => true, token);
        Assert.AreEqual("pod", joined.Text);
        Assert.AreEqual(1, joined.Number);

        bob.ChangeCraft(craft, 1, "Mun Lander", "pod, tank");
        foreach (var builder in new[] { ann, bob })
        {
            var second = await builder.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 2, token);
            Assert.AreEqual("pod, tank", second.Text);
            Assert.AreEqual("Bob", second.Author);
        }

        ann.ChangeCraft(craft, 1, "Mun Lander", "pod, fin"); // Ann did not know of the tank yet
        ann.ChangeCraft(craft, 2, "Mun Lander", "pod, tank, fin");
        foreach (var builder in new[] { ann, bob })
        {
            var third = await builder.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 3, token);
            Assert.AreEqual("pod, tank, fin", third.Text, "A change of an older craft would take the tank away");
        }

        eve.ChangeCraft(craft, 3, "Broken", "nothing");
        eve.JoinCraft(craft);
        Assert.AreEqual("pod, tank, fin", (await eve.WaitForAsync<SharedCraftSnapshot>(_ => true, token)).Text, "Only builders can change it");

        ann.LeaveCraft(launched: true);
        Assert.IsTrue((await bob.WaitForAsync<BuilderLeftSnapshot>(s => s.Player == "Ann", token)).Launched);
        await eve.DisconnectForReconnectAsync(token);
        Assert.IsFalse((await bob.WaitForAsync<BuilderLeftSnapshot>(s => s.Player == "Eve", token)).Launched);
        bob.ChangeCraft(craft, 3, "Mun Lander 2", "tank");
        var renamed = await ann.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 1 && s.Crafts[0].Name == "Mun Lander 2", token);
        CollectionAssert.AreEqual(new[] { "Bob" }, renamed.Crafts[0].Players, "The craft stays without the player who began it");

        bob.LeaveCraft(launched: false);
        await ann.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 0, token);
        server.ThrowIfExited();
    }

    [TestMethod]
    public async Task InACareerOnlyMembersOfTheAgencyBuildAlongAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings =>
        {
            settings.GameMode = GameMode.Career;
            settings.AgencyForNewPlayers = "Together";
        });
        await using var ann = Bot("Ann");
        await using var bob = Bot("Bob");
        await using var rival = Bot("Rival");
        foreach (var bot in new[] { ann, bob, rival }) await bot.ConnectAsync(server.Port, token);
        rival.ArmExpectedDisconnect(_ => true);
        rival.LeaveAgency();
        await rival.WaitForDisconnectAsync(token);
        await rival.ConnectAsync(server.Port, token);
        var craft = Guid.NewGuid();

        ann.OpenCraft(craft, "Secret", "pod");
        await bob.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 1, token);
        rival.JoinCraft(craft);
        Assert.AreEqual(0, (await rival.WaitForAsync<SharedCraftsSnapshot>(_ => true, token)).Crafts.Count);
        rival.RequestCrafts();
        await rival.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 0, token);
        Assert.IsFalse(rival.Unread.OfType<SharedCraftSnapshot>().Any());
        server.ThrowIfExited();
    }

    private static BotClient Bot(string name) => new(name, name + "-" + Guid.NewGuid().ToString("N"));
}
