using System.Net;
using System.Text;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class AccountSwitchTests
{
    static LocalStore Store() => new(Path.Combine(Path.GetTempPath(), "siege-switch-" + Guid.NewGuid().ToString("N") + ".db"));

    /// <summary>A pretend Ubisoft with two made-up accounts: first@example.com and second@example.com.</summary>
    static UbiClient Ubisoft(bool twoFactor = false)
    {
        var ubi = new UbiClient(new StatusHandler(req =>
        {
            var path = req.RequestUri!.PathAndQuery;
            var auth = req.Headers.TryGetValues("Authorization", out var v) ? string.Join("", v) : "";
            if (path.Contains("/profiles/sessions", StringComparison.Ordinal))
            {
                var login = auth.StartsWith("Basic ", StringComparison.Ordinal) ? Encoding.UTF8.GetString(Convert.FromBase64String(auth[6..])) : auth;
                var who = login.Contains("second", StringComparison.Ordinal) ? "second" : "first";
                if (twoFactor && who == "second" && auth.StartsWith("Basic ", StringComparison.Ordinal))
                    return (HttpStatusCode.OK, """{"twoFactorAuthenticationTicket":"2fa-second"}""");
                return (HttpStatusCode.OK, Session(who));
            }
            foreach (var who in new[] { "first", "second" })
            {
                if (!path.Contains(who + "-id", StringComparison.Ordinal)) continue;
                if (path.Contains("full_profiles", StringComparison.Ordinal)) return (HttpStatusCode.OK, """{"platform_families_full_profiles":[]}""");
                return (HttpStatusCode.OK, $$"""{"profiles":[{"profileId":"{{who}}-id","userId":"{{who}}-id","nameOnPlatform":"{{Name(who)}}","platformType":"uplay"}]}""");
            }
            return (HttpStatusCode.NotFound, "{}");
        }));
        ubi.Cache.Spacing = TimeSpan.Zero;
        return ubi;
    }

    static string Name(string who) => who == "first" ? "FirstPlayer" : "SecondPlayer";
    static string Session(string who) => $$"""{"ticket":"t-{{who}}","sessionId":"s-{{who}}","rememberMeTicket":"r-{{who}}","userId":"{{who}}-id","nameOnPlatform":"{{Name(who)}}","expiration":"2099-01-01T00:00:00Z"}""";
    static SiegeData Data(UbiClient ubi, LocalStore store, ISecretStore secrets) =>
        new(new StatsCcClient(() => null, new RouteHandler(_ => "{}")), ubi, store, secrets, new ArenyzeClient(() => null));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Switching_accounts_replaces_you_everywhere(bool signOutFirst)
    {
        using var store = Store();
        var secrets = new MemorySecretStore();
        var data = Data(Ubisoft(), store, secrets);
        await data.SignInAsync("first@example.com", "made-up", CancellationToken.None);
        await data.RefreshHeaderAsync(data.SelfProfileId!, CancellationToken.None);
        Assert.Equal("first-id", data.SelfProfileId);
        Assert.Equal("FirstPlayer", data.CachedSelfHeader()?.Username);

        if (signOutFirst)
        {
            await data.SignOutAsync();
            Assert.Null(data.SelfProfileId);
            Assert.Null(data.AccountName);
            Assert.Null(data.CachedSelfHeader());
        }
        await data.SignInAsync("second@example.com", "made-up", CancellationToken.None);
        Assert.Equal("second-id", data.SelfProfileId);
        Assert.Equal("SecondPlayer", data.AccountName);
        Assert.Null(data.CachedSelfHeader());
        Assert.Equal("SecondPlayer", (await data.RefreshHeaderAsync(data.SelfProfileId!, CancellationToken.None)).Username);
        Assert.Equal("second-id", data.CachedSelfHeader()?.ProfileId);

        var match = await data.LookupNamesAsync(["FirstPlayer", "SecondPlayer"], "manual", CancellationToken.None, lookupPlayers: false);
        var you = Assert.Single(match.TeamA.Concat(match.TeamB), row => row.IsSelf);
        Assert.Equal("SecondPlayer", you.Name);
        Assert.Equal("second-id", Data(Ubisoft(), store, secrets).SelfProfileId);
    }

    [Fact]
    public async Task Switching_works_when_the_second_account_needs_a_code()
    {
        using var store = Store();
        var data = Data(Ubisoft(twoFactor: true), store, new MemorySecretStore());
        await data.SignInAsync("first@example.com", "made-up", CancellationToken.None);
        await data.SignOutAsync();
        await data.SignInAsync("second@example.com", "made-up", CancellationToken.None);
        Assert.True(data.NeedsTwoFactor);
        await data.CompleteTwoFactorAsync("123456", CancellationToken.None);
        Assert.Equal("second-id", data.SelfProfileId);
        Assert.Equal("SecondPlayer", data.AccountName);
    }

    [Fact]
    public void A_pc_already_stuck_on_the_old_account_is_repaired_at_startup()
    {
        using var store = Store();
        store.Set("self", "first-id");
        store.Set("self-header", new CachedSelfProfile { SavedAt = DateTimeOffset.UtcNow, Header = new PlayerHeader { ProfileId = "first-id", Username = "FirstPlayer" } }.ToJson());
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "t", UbiSessionId = "s", UbiProfileId = "second-id", UbiName = "SecondPlayer", UbiExpiration = DateTimeOffset.UtcNow.AddHours(1) });
        var data = Data(Ubisoft(), store, secrets);
        Assert.Equal("second-id", data.SelfProfileId);
        Assert.Null(data.CachedSelfHeader());
    }

    [Fact]
    public async Task A_renewal_that_finishes_after_sign_out_does_not_sign_the_old_account_back_in()
    {
        using var store = Store();
        var secrets = new MemorySecretStore();
        secrets.Save(new SecretBlob { UbiTicket = "old", UbiSessionId = "s", UbiRemember = "r-first", UbiProfileId = "first-id", UbiName = "FirstPlayer", UbiExpiration = DateTimeOffset.UtcNow.AddHours(-1) });
        var asked = new TaskCompletionSource();
        var answer = new TaskCompletionSource();
        var data = Data(new UbiClient(new SlowHandler(asked, answer, Session("first"))), store, secrets);
        var pending = data.PresenceAsync(CancellationToken.None);
        await asked.Task;
        await data.SignOutAsync();
        answer.SetResult();
        Assert.False((await pending).SignedIn);
        Assert.False(data.HasUbisoftSession);
        Assert.Null(data.SelfProfileId);
        Assert.Null(secrets.Load().UbiTicket);
    }

    sealed class SlowHandler(TaskCompletionSource asked, TaskCompletionSource answer, string body) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            asked.TrySetResult();
            await answer.Task;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}