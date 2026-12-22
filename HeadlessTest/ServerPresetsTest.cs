using HeadlessTest.Infrastructure;
using LmpCommon.Agency;
using LmpCommon.Enums;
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
/// A host starts the server with one option and two players join. Shows that they then have what Documentation/Presets.md
/// promises, and that the preset leaves the host's own settings alone.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ServerPresetsTest
{
    private const string Subject = "crewReport@KerbinSrfLandedLaunchPad";

    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task SharedBaseGivesEverybodyOneAgencyAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await StartAsync("sharedbase", token);
        await using var a = Bot("SharedA");
        await using var b = Bot("SharedB");
        var first = await a.ConnectAsync(server.Port, token);
        var second = await b.ConnectAsync(server.Port, token);

        Assert.AreEqual(first.MyAgencyId, second.MyAgencyId, "Both players must be in one agency");
        var agency = second.Agencies.Single();
        Assert.AreEqual("Shared Base", agency.Name);
        Assert.IsFalse(agency.IsSolo);
        CollectionAssert.AreEquivalent(new[] { a.Identity, b.Identity }, agency.Members.ToArray());

        Launch(a, "LaunchPad");
        Assert.AreEqual(0, (await SitesAfterReconnectAsync(b, a, server.Port, token)).Length, "Nobody owns a site in a shared base");
        Assert.IsTrue(await RecruitReachesAsync(a, b, token), "The kerbals are shared");
        Assert.IsTrue(await ContractReachesAsync(a, b, token), "The contracts are shared");
        Assert.IsTrue(await ExperimentReachesAsync(a, b, server.Port, token), "The experiments are shared");
        AssertHostSettings(server);
    }

    [DataTestMethod]
    [DataRow("bases", false)]
    [DataRow("rivals", true)]
    public async Task SeparateBasesKeepTheirOwnAsync(string preset, bool rivals)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var token = deadline.Token;
        await using var server = await StartAsync(preset, token);
        await using var a = Bot("BaseA");
        await using var b = Bot("BaseB");
        var agencyA = (await a.ConnectAsync(server.Port, token)).MyAgencyId;
        var agencyB = (await b.ConnectAsync(server.Port, token)).MyAgencyId;
        Assert.AreNotEqual(agencyA, agencyB);

        var craft = Launch(a, "LaunchPad");
        await WaitSiteAsync(b, "LaunchPad", agencyA, token);
        Launch(b, "LaunchPad");
        Launch(b, "Runway");
        await WaitSiteAsync(a, "Runway", agencyB, token);
        Launch(a, "Woomerang_Launch_Site");
        CollectionAssert.AreEquivalent(new[] { ("LaunchPad", agencyA), ("Runway", agencyB) }, await SitesAfterReconnectAsync(a, b, server.Port, token),
            "The first launch from a free site claims it, and only the first");

        b.AcquireControl(craft, true);
        await b.WaitForAsync<ControlSnapshot>(s => s.VesselId == craft && s.Player == b.Name && !s.Granted, token);
        Assert.IsTrue((await a.WaitForAsync<EconomyStateBot>(_ => true, token)).State.Ready, "Trade needs the server's economy");

        Assert.IsFalse(await RecruitReachesAsync(a, b, token), "Each agency has its own kerbals");
        await AssertKerbalsDoNotCollideAsync(a, b, token);
        Assert.IsFalse(await ContractReachesAsync(a, b, token), "Each agency has its own contracts");
        Assert.AreEqual(!rivals, await ExperimentReachesAsync(a, b, server.Port, token), "Only rivals repeat each other's experiments");
        b.RequestSettings();
        var settings = await b.WaitForAsync<SettingsSnapshot>(_ => true, token);
        Assert.IsTrue(settings.ClaimLaunchSites);
        Assert.AreEqual(rivals, settings.HideCraft, "Only rivals hide their craft");
        Assert.AreEqual(rivals, settings.RelaysNeedAgreement, "Only rivals need an agreement to use each other's relays");
        AssertHostSettings(server);
    }

    private Task<ServerProcess> StartAsync(string preset, CancellationToken token) => ServerProcess.StartAsync(TestContext, token, settings =>
    {
        settings.GameMode = GameMode.Sandbox;
        settings.Description = "Kept by the preset";
        settings.AdminPassword = "kept-too";
    }, preset);

    private static void AssertHostSettings(ServerProcess server)
    {
        var settings = LunaXmlSerializer.ReadXmlFromPath<GeneralSettingsDefinition>(Path.Combine(server.Root, "Config", "GeneralSettings.xml"));
        Assert.AreEqual(GameMode.Career, settings.GameMode);
        Assert.AreEqual("Kept by the preset", settings.Description);
        Assert.AreEqual("kept-too", settings.AdminPassword);
        Assert.IsFalse(settings.ModControl);
        server.ThrowIfExited();
    }

    private static BotClient Bot(string name) => new(name, name + "-" + Guid.NewGuid().ToString("N"));

    private static Guid Launch(BotClient bot, string site)
    {
        var craft = Guid.NewGuid();
        var text = AgencyVesselOwnershipTest.FixtureVessel(craft, $"From {site}", (uint)craft.GetHashCode() | 1);
        bot.UploadVessel(craft, text.Replace("sit = ORBITING", $"sit = PRELAUNCH\nlaunchedFrom = {site}"));
        return craft;
    }

    private static Task WaitSiteAsync(BotClient bot, string site, Guid owner, CancellationToken token)
        => bot.WaitForAsync<AgencySyncSnapshot>(s => s.LaunchSites.Any(entry => entry.SiteId == site && entry.AgencyId == owner), token);

    private static async Task<(string, Guid)[]> SitesAfterReconnectAsync(BotClient bot, BotClient other, int port, CancellationToken token)
        => (await ReconnectAsync(bot, other, port, token)).LaunchSites.Select(s => (s.SiteId, s.AgencyId)).ToArray();

    private static async Task<AgencySyncSnapshot> ReconnectAsync(BotClient bot, BotClient other, int port, CancellationToken token)
    {
        // The reply proves that the server has handled everything this bot sent on the reliable channels before.
        await RosterAsync(bot, token);
        await bot.DisconnectForReconnectAsync(token);
        await other.WaitForAsync<PlayerLeftSnapshot>(s => s.Player == bot.Name, token);
        return await bot.ConnectAsync(port, token);
    }

    private static async Task<bool> RecruitReachesAsync(BotClient from, BotClient to, CancellationToken token)
    {
        from.SendKerbal("Preset Kerman", "{\nname = Preset Kerman\ntype = Crew\nstate = Available\ntrait = Pilot\n}\n");
        Assert.IsTrue((await RosterAsync(from, token)).Kerbals.Any(k => k.Name == "Preset Kerman"));
        var roster = await RosterAsync(to, token);
        Assert.IsTrue(roster.Kerbals.Count(k => !k.Foreign) >= 4, "Everybody starts with four kerbals");
        return !roster.Kerbals.Single(k => k.Name == "Preset Kerman").Foreign;
    }

    /// <summary>
    /// KSP and the locks know a kerbal by the name. Everybody must see who flies the other agency's craft, but not use them.
    /// </summary>
    private static async Task AssertKerbalsDoNotCollideAsync(BotClient a, BotClient b, CancellationToken token)
    {
        var rosters = new[] { await RosterAsync(a, token), await RosterAsync(b, token) };
        var own = rosters.Select(r => r.Kerbals.Where(k => !k.Foreign).Select(k => k.Name).ToArray()).ToArray();
        var foreign = rosters.Select(r => r.Kerbals.Where(k => k.Foreign).Select(k => k.Name).ToArray()).ToArray();
        Assert.AreEqual(0, own[0].Intersect(own[1]).Count(), "Two agencies must not have a kerbal with the same name");
        CollectionAssert.AreEquivalent(own[0], foreign[1]);
        CollectionAssert.AreEquivalent(own[1], foreign[0]);

        // KSP reports a change when the craft of the other agency unloads.
        b.SendKerbal(own[0][0], $"name = {own[0][0]}\ntype = Unowned\nstate = Missing\n");
        Assert.IsFalse((await RosterAsync(b, token)).Kerbals.Single(k => k.Name == own[0][0]).ConfigNodeText.Contains("Missing"));
    }

    private static async Task<KerbalRosterSnapshot> RosterAsync(BotClient bot, CancellationToken token)
    {
        bot.RequestKerbals();
        return await bot.WaitForAsync<KerbalRosterSnapshot>(_ => true, token);
    }

    private static async Task<bool> ContractReachesAsync(BotClient from, BotClient to, CancellationToken token)
    {
        var sent = Guid.NewGuid();
        await OfferAsync(from, sent, token);
        // The server queues messages for a player in order, so what comes before the echo of its own contract is complete.
        await OfferAsync(to, Guid.NewGuid(), token);
        return to.UnreadContracts.Contains(sent);
    }

    private static async Task OfferAsync(BotClient bot, Guid contract, CancellationToken token)
    {
        bot.SendContract(contract, $"guid = {contract}\ntype = PresetContract\nstate = Offered\n");
        await bot.WaitForAsync<ContractsSnapshot>(s => s.Contracts.Contains(contract), token);
    }

    /// <summary>
    /// Both players join again, because a client only reads the experiments done so far when it joins.
    /// </summary>
    private static async Task<bool> ExperimentReachesAsync(BotClient from, BotClient to, int port, CancellationToken token)
    {
        from.SendScienceSubject(Subject, $"id = {Subject}\ntitle = Crew Report\ndsc = 1\nscv = 0\nsbv = 0.3\nsci = 1.5\ncap = 1.5\n");
        await ReconnectAsync(from, to, port, token);
        Assert.IsTrue(await KnowsExperimentAsync(from, token), "The player who did the experiment must not be able to repeat it");
        await ReconnectAsync(to, from, port, token);
        return await KnowsExperimentAsync(to, token);
    }

    private static async Task<bool> KnowsExperimentAsync(BotClient bot, CancellationToken token)
    {
        bot.RequestScenarios();
        return (await bot.WaitForAsync<ScenarioSnapshot>(_ => true, token)).Modules["ResearchAndDevelopment"].Contains(Subject, StringComparison.Ordinal);
    }
}
