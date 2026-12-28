namespace Server.Tests;

public sealed class SpaceTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Roles_decide_what_people_can_do()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "text");
        var user = await app.AddUser();

        string[] addresses =
        [
            "notes", "notes/a.md", "versions/a.md", "version/1/a.md", "files", "files/_assets/x.png",
            "comments?path=a.md", "members", "trash", "sites", "live",
        ];
        foreach (var address in addresses)
        {
            Assert.Equal(404, await user.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/{address}"));
        }

        await app.SetMember(space, user, "reader");
        Assert.Equal("text", await user.GetNoteText(space, "a.md"));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Put, $"/api/spaces/{space}/notes/a.md", new { text = "x", baseVersion = 1 }));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Delete, $"/api/spaces/{space}/notes/a.md"));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/move", new { from = "a.md", to = "b.md" }));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/files/_assets/x.png", new byte[1]));

        await app.SetMember(space, user, "writer");
        await user.SaveNote(space, "a.md", "changed", baseVersion: 1);
        var site = new { folder = "", slug = "x", settings = new { title = "x" }, isPublic = true };
        Assert.Equal(403, await user.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/members", new { email = user.Email, role = "owner" }));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/sites", site));

        var me = await user.Get("/api/me");
        var userId = me.GetProperty("user").GetText("userId");
        await app.Admin.Delete($"/api/spaces/{space}/members/{userId}");
        Assert.Equal(404, await user.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/notes"));
    }

    [Fact]
    public async Task Home_shows_only_changes_that_the_user_can_read()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "# Quests");
        var user = await app.AddUser();
        var homeWithoutRole = await user.Get("/api/home");
        Assert.DoesNotContain(space, homeWithoutRole.GetProperty("changes").GetFromEach("space"));

        await app.SetMember(space, user, "reader");
        var home = await user.Get("/api/home");
        Assert.Contains(space, home.GetProperty("spaces").GetFromEach("space"));
        Assert.Contains("Quests", home.GetProperty("changes").GetFromEach("title"));
    }

    [Fact]
    public async Task An_invite_can_make_someone_a_member()
    {
        var space = await app.AddSpace();
        var response = await app.Admin.Post($"/api/spaces/{space}/invites", new { role = "writer" });
        var invite = response.GetText("invite");

        var newUser = app.CreateVisitor();
        await newUser.Post("/api/accounts", new { name = "New", email = "new@example.com", TestApp.Password, invite });
        await newUser.SaveNote(space, "a.md", "text");
    }

    [Fact]
    public async Task The_last_owner_can_not_become_a_reader()
    {
        var space = await app.AddSpace();
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/members", new { app.Admin.Email, role = "reader" }));
        await app.Admin.Put($"/api/spaces/{space}", new { name = "Still mine", team = TestApp.Team, teamRole = "none" });
    }
}
