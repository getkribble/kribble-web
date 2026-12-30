using Microsoft.Extensions.DependencyInjection;
using Server.Accounts;

namespace Server.Tests;

public sealed class AccountTests : IClassFixture<TestApp>
{
    private readonly TestApp app;

    public AccountTests(TestApp app)
    {
        this.app = app;
        app.ChangeRemoteAddress();
    }

    [Fact]
    public async Task Only_the_first_account_needs_no_invite()
    {
        var visitor = app.CreateVisitor();
        var withoutInvite = new { name = "X", email = "x@example.com", password = TestApp.Password };
        Assert.Equal(403, await visitor.GetStatus(HttpMethod.Post, "/api/accounts", withoutInvite));

        var response = await app.Admin.Post($"/api/teams/{TestApp.Team}/invites", new { isOwner = false });
        var invite = response.GetText("invite");
        var first = new { name = "X", email = "x@example.com", password = TestApp.Password, invite };
        Assert.Equal(200, await visitor.GetStatus(HttpMethod.Post, "/api/accounts", first));

        // An invite works only once.
        var second = new { name = "Y", email = "y@example.com", password = TestApp.Password, invite };
        Assert.Equal(403, await visitor.GetStatus(HttpMethod.Post, "/api/accounts", second));
    }

    [Theory]
    [InlineData("Boss <boss@example.com>")]
    [InlineData("boss@example.com (Boss)")]
    [InlineData("boss")]
    public async Task An_account_needs_a_plain_email_address(string email)
    {
        var response = await app.Admin.Post($"/api/teams/{TestApp.Team}/invites", new { isOwner = false });
        var account = new { name = "X", email, password = TestApp.Password, invite = response.GetText("invite") };
        Assert.Equal(400, await app.CreateVisitor().GetStatus(HttpMethod.Post, "/api/accounts", account));
    }

    [Fact]
    public async Task An_invite_ends_with_the_rights_of_whoever_made_it()
    {
        var team = await app.AddTeam();
        var space = await app.AddSpace(team);
        var owner = await app.AddTeamMember(team, isOwner: true);
        await app.SetMember(space, owner, "owner");
        var teamInvite = await owner.Post($"/api/teams/{team}/invites", new { isOwner = true });
        var spaceInvite = await owner.Post($"/api/spaces/{space}/invites", new { role = "owner" });
        var me = await owner.Get("/api/me");
        await app.Admin.Delete($"/api/teams/{team}/members/{me.GetProperty("user").GetText("userId")}");

        foreach (var response in new[] { teamInvite, spaceInvite })
        {
            var account = new { name = "Z", email = "z@example.com", password = TestApp.Password, invite = response.GetText("invite") };
            Assert.Equal(403, await app.CreateVisitor().GetStatus(HttpMethod.Post, "/api/accounts", account));
        }
    }

    [Fact]
    public async Task An_owner_of_a_team_can_invite_to_its_spaces()
    {
        var team = await app.AddTeam();
        var space = await app.AddSpace(team);
        var owner = await app.AddTeamMember(team, isOwner: true);
        var invite = await owner.Post($"/api/spaces/{space}/invites", new { role = "reader" });

        var account = new { name = "Guest", email = "guest@example.com", password = TestApp.Password, invite = invite.GetText("invite") };
        Assert.Equal(200, await app.CreateVisitor().GetStatus(HttpMethod.Post, "/api/accounts", account));
    }

    [Theory]
    [InlineData("same-site", 403)]
    [InlineData("cross-site", 403)]
    [InlineData("same-origin", 200)]
    public async Task Other_websites_can_not_use_the_session(string site, int expectedStatus)
    {
        var space = await app.AddSpace();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/spaces/{space}/archive?name=a.md");
        request.Content = new ByteArrayContent("# A"u8.ToArray());
        request.Headers.Add("Sec-Fetch-Site", site);
        using var response = await app.Admin.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, (int)response.StatusCode);
    }

    /// <summary>Over HTTP, browsers only send the origin.</summary>
    [Theory]
    [InlineData("http://wiki.example.com", 403)]
    [InlineData("null", 403)]
    [InlineData("http://localhost", 200)]
    public async Task Other_websites_can_not_use_the_session_over_http(string origin, int expectedStatus)
    {
        var space = await app.AddSpace();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/spaces/{space}/archive?name=a.md");
        request.Content = new ByteArrayContent("# A"u8.ToArray());
        request.Headers.Add("Origin", origin);
        using var response = await app.Admin.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, (int)response.StatusCode);
    }

    [Fact]
    public async Task Administrators_add_and_remove_each_other_but_one_always_stays()
    {
        var user = await app.AddUser();
        Assert.Equal(403, await user.GetStatus(HttpMethod.Get, "/api/administrators"));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Post, "/api/administrators", new { user.Email }));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, "/api/administrators", new { email = "nobody@example.com" }));

        var first = (await app.Admin.Get("/api/administrators")).EnumerateArray().Single();
        var firstAddress = $"/api/administrators/{first.GetText("userId")}";
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Delete, firstAddress));

        await app.Admin.Post("/api/administrators", new { user.Email });
        var administrators = await user.Get("/api/administrators");
        Assert.Equal(2, administrators.GetArrayLength());

        // An access token never has the role.
        var token = await user.Post("/api/tokens", new { name = "script", canWrite = true });
        var script = app.CreateTokenUser(token.GetText("token"));
        Assert.Equal(403, await script.GetStatus(HttpMethod.Post, "/api/administrators", new { user.Email }));

        var me = await user.Get("/api/me");
        await app.Admin.Delete($"/api/administrators/{me.GetProperty("user").GetText("userId")}");
        Assert.Equal(403, await user.GetStatus(HttpMethod.Get, "/api/administrators"));
    }

    [Fact]
    public async Task People_sign_in_and_out()
    {
        var user = await app.AddUser();
        var browser = app.CreateVisitor();
        Assert.Equal(401, await browser.GetStatus(HttpMethod.Get, "/api/spaces"));
        Assert.Equal(401, await browser.GetStatus(HttpMethod.Post, "/api/session", new { user.Email, password = "wrong password" }));
        Assert.Equal(401, await browser.GetStatus(HttpMethod.Post, "/api/session", new { email = "nobody@example.com", TestApp.Password }));

        await browser.Post("/api/session", new { email = user.Email.ToUpperInvariant(), TestApp.Password });
        await browser.Get("/api/spaces");
        await browser.Delete("/api/session");
        Assert.Equal(401, await browser.GetStatus(HttpMethod.Get, "/api/spaces"));
    }

    [Fact]
    public async Task Changing_the_password_ends_all_sessions()
    {
        const string newPassword = "another password";

        var user = await app.AddUser();
        Assert.Equal(403, await user.GetStatus(HttpMethod.Put, "/api/me/password", new { current = "wrong password", next = newPassword }));
        await user.Put("/api/me/password", new { current = TestApp.Password, next = newPassword });
        Assert.Equal(401, await user.GetStatus(HttpMethod.Get, "/api/spaces"));
        await user.Post("/api/session", new { user.Email, password = newPassword });
    }

    [Fact]
    public async Task A_forgotten_password_can_be_reset()
    {
        var user = await app.AddUser();
        await using var scope = app.Services.CreateAsyncScope();
        var accountService = scope.ServiceProvider.GetRequiredService<AccountService>();
        var password = await accountService.ResetPasswordAsync(user.Email);

        Assert.Equal(401, await user.GetStatus(HttpMethod.Get, "/api/spaces"));
        Assert.Equal(401, await user.GetStatus(HttpMethod.Post, "/api/session", new { user.Email, TestApp.Password }));
        await user.Post("/api/session", new { user.Email, password });
    }

    [Fact]
    public async Task An_access_token_has_only_the_rights_it_was_given()
    {
        var space = await app.AddSpace();
        var otherSpace = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "text");
        var spaces = await app.Admin.Get("/api/spaces");
        var spaceId = spaces.EnumerateArray().First(item => item.GetText("slug") == space).GetText("id");

        var reader = await AddToken(new { name = "reader", canWrite = false, spaceIds = new[] { spaceId } });
        Assert.Equal("text", await reader.GetNoteText(space, "a.md"));
        var visibleSpaces = await reader.Get("/api/spaces");
        Assert.Equal([space], visibleSpaces.GetFromEach("slug"));
        Assert.Equal(404, await reader.GetStatus(HttpMethod.Get, $"/api/spaces/{otherSpace}/notes"));
        Assert.Equal(403, await reader.GetStatus(HttpMethod.Put, $"/api/spaces/{space}/notes/a.md", new { text = "x", baseVersion = 1 }));
        Assert.Equal(403, await reader.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/comments?path=a.md", new { text = "x" }));
        var comment = await app.Admin.Post($"/api/spaces/{space}/comments?path=a.md", new { text = "x" });
        Assert.Equal(403, await reader.GetStatus(HttpMethod.Delete, $"/api/spaces/{space}/comments/{comment.GetText("id")}?path=a.md"));

        await app.AddTeam();
        Assert.Equal([TestApp.Team], (await reader.Get("/api/teams")).GetFromEach("slug"));
        Assert.Equal(403, await reader.GetStatus(HttpMethod.Get, "/api/teams/other-team"));

        // Accounts, members and spaces are closed to access tokens, even with write access.
        var writer = await AddToken(new { name = "writer", canWrite = true });
        await writer.SaveNote(otherSpace, "b.md", "text");
        Assert.Equal(403, await writer.GetStatus(HttpMethod.Get, "/api/tokens"));
        Assert.Equal(403, await writer.GetStatus(HttpMethod.Post, "/api/tokens", new { name = "x", canWrite = true }));
        Assert.Equal(403, await writer.GetStatus(HttpMethod.Post, $"/api/teams/{TestApp.Team}/invites", new { isOwner = false }));
        Assert.Equal(403, await writer.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/members", new { email = "a@b.c", role = "owner" }));
        Assert.Equal(403, await writer.GetStatus(HttpMethod.Delete, $"/api/spaces/{space}"));

        var tokens = await app.Admin.Get("/api/tokens");
        foreach (var id in tokens.GetFromEach("id"))
        {
            await app.Admin.Delete($"/api/tokens/{id}");
        }

        Assert.Equal(401, await reader.GetStatus(HttpMethod.Get, "/api/spaces"));
    }

    /// <summary>Returns a client that uses a new access token of the administrator.</summary>
    private async Task<TestUser> AddToken(object request)
    {
        var response = await app.Admin.Post("/api/tokens", request);

        return app.CreateTokenUser(response.GetText("token"));
    }
}
