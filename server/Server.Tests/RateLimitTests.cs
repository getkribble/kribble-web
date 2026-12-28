using System.Net;
using System.Net.Http.Json;

namespace Server.Tests;

public sealed class ProxyTestApp : TestApp
{
    public ProxyTestApp(PostgresFixture postgres) : base(postgres)
    {
        ExtraSettings["Proxies:0"] = "10.0.0.5/32";
    }
}

/// <summary>
/// In a class of its own with its own servers, because these tests block sign-ins from some addresses for a minute.
/// </summary>
public sealed class RateLimitTests(TestApp app, ProxyTestApp appWithProxy) : IClassFixture<TestApp>, IClassFixture<ProxyTestApp>
{
    [Theory]
    [InlineData("203.0.113.1", false)]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.18.0.2", true)]
    [InlineData("::ffff:192.168.1.2", true)]
    public async Task Only_a_proxy_in_a_private_network_can_say_who_a_visitor_is(string sender, bool isBelieved)
    {
        Assert.Equal(isBelieved, await CanSignInAsManyVisitors(app, sender));
    }

    [Theory]
    [InlineData("10.0.0.5", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.1.2.3", false)]
    public async Task Only_the_proxy_from_the_settings_can_say_who_a_visitor_is(string sender, bool isBelieved)
    {
        Assert.Equal(isBelieved, await CanSignInAsManyVisitors(appWithProxy, sender));
    }

    /// <summary>Sends more requests than the rate limit allows, each with another forwarded address.</summary>
    private static async Task<bool> CanSignInAsManyVisitors(TestApp app, string sender)
    {
        app.RemoteAddress = sender;
        var visitorNetwork = Random.Shared.Next(1, 255);
        for (var i = 0; i < 25; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session");
            request.Content = JsonContent.Create(new { email = "a@example.com", password = "x" });
            request.Headers.Add("X-Forwarded-For", $"198.51.{visitorNetwork}.{i}");
            using var response = await app.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return false;
            }
        }

        return true;
    }
}
