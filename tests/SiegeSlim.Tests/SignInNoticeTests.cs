using System.Net;
using System.Text;
using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class SignInNoticeTests
{
    sealed class Recorder : HttpMessageHandler
    {
        public List<(Uri Uri, string Auth, string Code)> Sent { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string Header(string name) => request.Headers.TryGetValues(name, out var v) ? string.Join(",", v) : "";
            Sent.Add((request.RequestUri!, Header("Authorization"), Header("Ubi-2faCode")));
            const string body = "{\"ticket\":\"T\",\"sessionId\":\"S\",\"rememberMeTicket\":\"R\",\"userId\":\"U\"}";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    [Fact]
    public async Task LoginAndCodeOnlyGoToUbisoftOverHttps()
    {
        var recorder = new Recorder();
        using var client = new UbiClient(recorder);
        await client.LoginAsync("someone@example.com", "not-a-real-password", CancellationToken.None);
        await client.CompleteTwoFactorAsync("ticket", "123456", CancellationToken.None);
        Assert.Equal(2, recorder.Sent.Count);
        Assert.All(recorder.Sent, r =>
        {
            Assert.Equal("https", r.Uri.Scheme);
            Assert.Equal("public-ubiservices.ubi.com", r.Uri.Host);
            Assert.Equal("", r.Uri.Query);
        });
        Assert.StartsWith("Basic ", recorder.Sent[0].Auth);
        Assert.Equal("123456", recorder.Sent[1].Code);
    }

    [Fact]
    public void NoticeShowsUntilAcceptedAndSkipsPeopleAlreadySignedIn()
    {
        var preferences = new AppPreferences();
        Assert.True(SignInNotice.ShouldShow(preferences, signedIn: false));
        Assert.False(SignInNotice.ShouldShow(preferences, signedIn: true));
        preferences.SignInNoticeAccepted = true;
        var saved = System.Text.Json.JsonSerializer.Deserialize<AppPreferences>(System.Text.Json.JsonSerializer.Serialize(preferences))!;
        Assert.False(SignInNotice.ShouldShow(saved, signedIn: false));
    }
}