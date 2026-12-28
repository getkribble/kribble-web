using System.Text.Json;

namespace Server.Tests;

/// <summary>
/// Duplicate names are detected by the database, also when they are added at the same
/// time. The error message must be readable. Pages and teams have their own tests.
/// </summary>
public sealed class TakenNamesTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task An_email_address_has_one_account()
    {
        var invite = await app.Admin.Post($"/api/teams/{TestApp.Team}/invites", new { isOwner = false });
        var request = new { name = "Someone", email = app.Admin.Email, password = TestApp.Password, invite = invite.GetText("invite") };

        await CheckConflict(app.CreateVisitor(), "/api/accounts", request, "There is already an account with this email address.");
    }

    [Fact]
    public async Task An_address_has_one_space_and_one_site()
    {
        var space = await app.AddSpace();
        var sameSpace = new { name = "The same", slug = space, team = TestApp.Team, teamRole = "writer" };
        await CheckConflict(app.Admin, "/api/spaces", sameSpace, "There is already a space at this address.");

        var site = new { folder = "", slug = space, target = "", isPublic = false, settings = new { title = "Docs" } };
        await app.Admin.Post($"/api/spaces/{space}/sites", site);
        await CheckConflict(app.Admin, $"/api/spaces/{space}/sites", site, "There is already a site at this address.");
    }

    private static async Task CheckConflict(TestUser user, string address, object body, string expectedMessage)
    {
        using var response = await user.Send(HttpMethod.Post, address, body);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(409, (int)response.StatusCode);
        Assert.Equal(expectedMessage, JsonDocument.Parse(json).RootElement.GetText("detail"));
    }
}
