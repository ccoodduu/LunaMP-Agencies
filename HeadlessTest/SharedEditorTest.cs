using HeadlessTest.Infrastructure;
using LmpCommon.Craft;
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

        string Craft(string name, params string[] parts) => $"ship = {name}\n" + string.Concat(parts.Select((part, i) =>
            $"PART\n{{\npart = {part}\npos = 0,{i},0\nrot = 0,0,0,1\n{(i == 0 ? string.Concat(parts.Skip(1).Select(p => $"link = {p}\n")) : "")}}}\n"));
        string Parts(string text) => string.Join(" ", CraftNode.Parse(text).Nodes.Select(n => n["part"]));

        ann.OpenCraft(craft, Craft("Mun Lander", "pod_1"));
        Assert.AreEqual(1, (await ann.WaitForAsync<SharedCraftSnapshot>(_ => true, token)).Number, "The author must know the number for the next change");
        var offered = await bob.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 1, token);
        Assert.AreEqual("Mun Lander", offered.Crafts[0].Name);
        CollectionAssert.AreEqual(new[] { "Ann" }, offered.Crafts[0].Players);

        bob.JoinCraft(craft);
        var joined = await bob.WaitForAsync<SharedCraftSnapshot>(_ => true, token);
        Assert.AreEqual("pod_1", Parts(joined.Text));
        Assert.AreEqual(1, joined.Number);

        bob.ChangeCraft(craft, 1, Craft("Mun Lander", "pod_1", "tank_2"));
        foreach (var builder in new[] { ann, bob })
        {
            var second = await builder.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 2, token);
            Assert.AreEqual("pod_1 tank_2", Parts(second.Text));
            Assert.AreEqual("Bob", second.Author);
        }

        ann.ChangeCraft(craft, 1, Craft("Mun Lander", "pod_1", "fin_3")); // Ann did not know of the tank yet
        ann.ChangeCraft(craft, 2, Craft("Mun Lander", "pod_1", "tank_2", "fin_3"));
        foreach (var builder in new[] { ann, bob })
        {
            var third = await builder.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 3, token);
            Assert.AreEqual("pod_1 tank_2 fin_3", Parts(third.Text), "A change of an older craft would take the tank away");
        }

        eve.ChangeCraft(craft, 3, Craft("Broken", "nothing_9"));
        eve.JoinCraft(craft);
        Assert.AreEqual("pod_1 tank_2 fin_3", Parts((await eve.WaitForAsync<SharedCraftSnapshot>(_ => true, token)).Text), "Only builders can change it");

        eve.ChangeCraft(craft, 3, Craft("Mun Lander", "pod_1", "fin_3"), "tank_2");
        var held = await bob.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Single().Held.Sum() == 1, token);
        Assert.AreEqual(1, held.Crafts[0].Held[Array.IndexOf(held.Crafts[0].Players, "Eve")]);
        Assert.AreEqual("pod_1 fin_3", Parts((await bob.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 4, token)).Text));
        await eve.DisconnectForReconnectAsync(token);
        Assert.IsFalse((await bob.WaitForAsync<BuilderLeftSnapshot>(s => s.Player == "Eve", token)).Launched);
        Assert.AreEqual("pod_1 fin_3 tank_2", Parts((await bob.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 5, token)).Text), "Eve had the tank in the hand");

        ann.ChangeCraft(craft, 5, Craft("Mun Lander", "pod_1", "tank_2"), "fin_3");
        await bob.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 6, token);
        bob.ChangeCraft(craft, 6, Craft("Mun Lander 2", "tank_2"));
        await ann.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 7, token);
        ann.LeaveCraft(launched: true);
        var annLeft = await bob.WaitForAsync<BuilderLeftSnapshot>(s => s.Player == "Ann", token);
        Assert.IsTrue(annLeft.Launched);
        CollectionAssert.AreEqual(new[] { "fin" }, annLeft.LostParts.ToArray(), "The fin hung on the pod, which is gone");
        var renamed = await ann.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 1 && s.Crafts[0].Name == "Mun Lander 2" && s.Crafts[0].Players.Length == 1, token);
        CollectionAssert.AreEqual(new[] { "Bob" }, renamed.Crafts[0].Players, "The craft stays without the player who began it");

        ann.JoinCraft(craft);
        await ann.WaitForAsync<SharedCraftSnapshot>(s => s.Number == 7, token);
        bob.ChangeCraft(craft, 7, Craft("Mun Lander 2", "tank_2", "tank_2"));
        await bob.WaitForAsync<BuilderLeftSnapshot>(s => s.Player == "Bob", token);
        await ann.WaitForAsync<BuilderLeftSnapshot>(s => s.Player == "Bob", token);
        ann.LeaveCraft(launched: false);
        await bob.WaitForAsync<SharedCraftsSnapshot>(s => s.Crafts.Count == 0, token);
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

        ann.OpenCraft(craft, "ship = Secret\nPART\n{\npart = pod_1\npos = 0,0,0\nrot = 0,0,0,1\n}\n");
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
