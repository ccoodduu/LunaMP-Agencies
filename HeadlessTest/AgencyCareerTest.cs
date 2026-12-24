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

        await server.RestartAsync(null, token);
        foreach (var bot in new[] { buyer, member })
        {
            await bot.DisconnectForReconnectAsync(token);
            await bot.ConnectAsync(server.Port, token);
            AssertBought(true, await CareerAsync(bot, token), bot.Name);
        }

        buyer.SendExperimentalPart("solidBooster.v2", 0);
        await member.WaitForAsync<ProgressSnapshot>(p => p.Kind == "experimental part", token);
        StringAssert.DoesNotMatch((await CareerAsync(member, token))["ResearchAndDevelopment"], new Regex("solidBooster.v2"));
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
