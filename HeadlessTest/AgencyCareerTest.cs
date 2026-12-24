using HeadlessTest.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// What an agency has belongs to all its members, also after they join again, and to nobody else: strategies and the experimental parts of a
/// contract. There is one space center, so everybody has the same buildings. A player who joined again had all of them at the first level,
/// and a craft on the launch pad fell on the ground below it.
/// </summary>
[TestClass]
[DoNotParallelize]
public class AgencyCareerTest
{
    private const string Building = "SpaceCenter/VehicleAssemblyBuilding";
    private static readonly string[] Kinds = { "strategy", "experimental part" };

    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task MembersOfASharedBaseKeepWhatTheyBoughtAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var buyer = Bot("Buyer");
        await using var member = Bot("Member");
        await buyer.ConnectAsync(server.Port, token);
        await member.ConnectAsync(server.Port, token);

        Buy(buyer);
        foreach (var kind in Kinds.Append("building")) await member.WaitForAsync<ProgressSnapshot>(p => p.Kind == kind, token);

        foreach (var bot in new[] { buyer, member }) await bot.DisconnectForReconnectAsync(token); // on a busy machine the restart takes longer than a connection lasts
        await server.RestartAsync(null, token);
        foreach (var bot in new[] { buyer, member })
        {
            await bot.ConnectAsync(server.Port, token);
            AssertBought(true, await CareerAsync(bot, token), bot.Name);
        }

        // KSP takes every strategy in the list for active.
        buyer.SendStrategy("PatentsLicensingCfg", "name = PatentsLicensingCfg\nfactor = 0.1\nisActive = True\n");
        buyer.SendStrategy("AppreciationCampaignCfg", "name = AppreciationCampaignCfg\nfactor = 0.25\nisActive = False\n");
        for (var i = 0; i < 2; i++) await member.WaitForAsync<ProgressSnapshot>(p => p.Kind == "strategy", token);
        var strategies = Regex.Matches((await CareerAsync(member, token))["StrategySystem"], @"name = (\w+Cfg)").Select(m => m.Groups[1].Value);
        Assert.AreEqual("PatentsLicensingCfg", string.Join(", ", strategies));

        // KSP cannot read a list of these parts with anything else in it, and takes a count of zero for a part that may be used.
        async Task<string> PartsAsync(string part, int count)
        {
            buyer.SendExperimentalPart(part, count);
            await member.WaitForAsync<ProgressSnapshot>(p => p.Kind == "experimental part", token);
            return Regex.Match((await CareerAsync(member, token))["ResearchAndDevelopment"], @"ExpParts\s*\{([^}]*)\}").Groups[1].Value.Trim();
        }

        Assert.AreEqual("solidBooster.v2 = 3", await PartsAsync("solidBooster.v2", 3));
        StringAssert.Matches(await PartsAsync("liquidEngine", 1), new Regex(@"^solidBooster\.v2 = 3\s+liquidEngine = 1$"));
        Assert.AreEqual("liquidEngine = 1", await PartsAsync("solidBooster.v2", 0));
        Assert.AreEqual("", await PartsAsync("liquidEngine", 0));
        Assert.AreEqual("", await PartsAsync("liquidEngine", 0));
        Assert.IsFalse((await CareerAsync(member, token))["ResearchAndDevelopment"].Contains("ExpParts"));
    }

    [TestMethod]
    public async Task OtherAgenciesGetNothingOfItAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "bases");
        await using var buyer = Bot("Buyer");
        await using var rival = Bot("Rival");
        await using var newcomer = Bot("Newcomer");
        await buyer.ConnectAsync(server.Port, token);
        await rival.ConnectAsync(server.Port, token);

        Buy(buyer);
        AssertBought(true, await CareerAsync(buyer, token), buyer.Name);
        AssertBought(false, await CareerAsync(rival, token), rival.Name);
        await rival.WaitForAsync<ProgressSnapshot>(p => p.Kind == "building", token);
        Assert.AreEqual("", string.Join(", ", rival.ProgressKinds.Intersect(Kinds)), "The game of a rival changes its career");
        await newcomer.ConnectAsync(server.Port, token);
        AssertBought(false, await CareerAsync(newcomer, token), newcomer.Name);
    }

    /// <summary>
    /// Each one sent its new total, and the last one won: two rockets that were launched at the same time cost as much as one.
    /// </summary>
    [TestMethod]
    public async Task MembersWhoSpendAtTheSameTimeBothPayAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, preset: "sharedbase");
        await using var a = Bot("Anna");
        await using var b = Bot("Bob");
        var start = (await a.ConnectAsync(server.Port, token)).Agencies.Single().Funds;
        await b.ConnectAsync(server.Port, token);

        a.SendFunds(-8878, "VesselRollout");
        b.SendFunds(-6894, "VesselRollout");
        a.SendFunds(4800, "Progression");
        var total = start - 8878 - 6894 + 4800;
        foreach (var (bot, changes) in new[] { (a, 2), (b, 1) })
            await bot.WaitForAsync<ProgressSnapshot>(p => p.Kind == "funds" && p.Total == total && p.Counted == changes, token);

        b.SendFunds(-1e9);
        await a.WaitForAsync<ProgressSnapshot>(p => p.Kind == "funds" && p.Total == 0 && p.Counted == 2, token);
        await b.DisconnectForReconnectAsync(token);
        await b.ConnectAsync(server.Port, token);
        a.SendFunds(100);
        await b.WaitForAsync<ProgressSnapshot>(p => p.Kind == "funds" && p.Total == 100 && p.Counted == 0, token);
    }

    private static BotClient Bot(string name) => new(name, name + "-" + Guid.NewGuid().ToString("N"));

    private static void Buy(BotClient bot)
    {
        bot.UpgradeBuilding(Building, 1, 0.5f);
        bot.SendStrategy("AppreciationCampaignCfg", "name = AppreciationCampaignCfg\nfactor = 0.25\n");
        bot.SendExperimentalPart("solidBooster.v2", 2);
    }

    private static async Task<IReadOnlyDictionary<string, string>> CareerAsync(BotClient bot, CancellationToken token)
    {
        bot.RequestScenarios();
        return (await bot.WaitForAsync<ScenarioSnapshot>(_ => true, token)).Modules;
    }

    private static void AssertBought(bool expected, IReadOnlyDictionary<string, string> career, string player)
    {
        var level = Regex.Match(career["ScenarioUpgradeableFacilities"], Regex.Escape(Building) + @"\s*\{\s*lvl = (\S+)").Groups[1].Value;
        Assert.AreEqual("0.5", level, $"The level of the building for {player}");
        Assert.AreEqual(expected, career["StrategySystem"].Contains("AppreciationCampaignCfg"), $"The strategy for {player}");
        Assert.AreEqual(expected, career["ResearchAndDevelopment"].Contains("solidBooster.v2 = 2"), $"The experimental part for {player}");
    }
}
