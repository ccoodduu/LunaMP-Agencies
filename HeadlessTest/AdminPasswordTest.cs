using HeadlessTest.Infrastructure;
using LmpCommon.Enums;
using LmpCommon.Message.Types;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace HeadlessTest;

/// <summary>
/// Guessing the admin password in the game. The rules themselves are tested in ServerTest.
/// </summary>
[TestClass]
[DoNotParallelize]
public class AdminPasswordTest
{
    private const string Password = "a good password";

    public TestContext TestContext { get; set; }

    [TestMethod]
    public async Task GuessingInTheGameEndsAfterAFewTriesButNotForTheHostAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var token = deadline.Token;
        await using var server = await ServerProcess.StartAsync(TestContext, token, settings => settings.AdminPassword = Password);
        await using var host = new BotClient("Host", "host-" + Guid.NewGuid().ToString("N"));
        await using var guest = new BotClient("Guest", "guest-" + Guid.NewGuid().ToString("N"));
        await host.ConnectAsync(server.Port, token);
        var agency = (await guest.ConnectAsync(server.Port, token)).MyAgencyId;

        async Task<AdminResponse> KickAsync(BotClient bot, string password, string player)
        {
            bot.Kick(password, player);
            return (await bot.WaitForAsync<AdminReplySnapshot>(_ => true, token)).Response;
        }

        Assert.AreEqual(AdminResponse.Error, await KickAsync(host, Password, "Nobody"), "the password is right, but there is no such player");
        for (var i = 0; i < 3; i++) Assert.AreEqual(AdminResponse.InvalidPassword, await KickAsync(guest, "guess", "Host"));
        for (var i = 0; i < 2; i++)
        {
            guest.SendAdmin("guess", AgencyAdminOp.Delete, agency, "");
            StringAssert.Contains((await guest.WaitForAsync<AgencyReplySnapshot>(_ => true, token)).Message, "rejected");
        }

        Assert.AreEqual(AdminResponse.TooManyWrongPasswords, await KickAsync(guest, Password, "Host"), "the right password must not be found out either");
        guest.SendAdmin(Password, AgencyAdminOp.Delete, agency, "");
        StringAssert.Contains((await guest.WaitForAsync<AgencyReplySnapshot>(_ => true, token)).Message, "Too many");

        guest.ArmExpectedDisconnect(reason => reason.Contains("Kicked", StringComparison.Ordinal));
        Assert.AreEqual(AdminResponse.Ok, await KickAsync(host, Password, "Guest"), "both have the address 127.0.0.1");
        await guest.WaitForDisconnectAsync(token);
        StringAssert.Contains(server.LogTail, "Guest gave a wrong admin password");
    }
}
