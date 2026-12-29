namespace Server.Tests;

public sealed class TeamTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Members_can_do_in_a_space_what_it_lets_the_team_do()
    {
        var team = await app.AddTeam();
        var writable = await app.AddSpace(team);
        var readable = await app.AddSpace(team, teamRole: "reader");
        var hidden = await app.AddSpace(team, teamRole: "none");

        var member = await app.AddTeamMember(team);
        await member.SaveNote(writable, "a.md", "text");
        Assert.Equal(403, await member.GetStatus(HttpMethod.Put, $"/api/spaces/{readable}/notes/a.md", new { text = "x", baseVersion = 0 }));
        Assert.Equal(404, await member.GetStatus(HttpMethod.Get, $"/api/spaces/{hidden}/notes"));

        var spaces = await member.Get("/api/spaces");
        Assert.Equivalent(new[] { writable, readable }, spaces.GetFromEach("slug"), strict: true);
    }

    [Fact]
    public async Task Owners_manage_the_team_and_its_spaces_but_not_the_hidden_ones()
    {
        var team = await app.AddTeam();
        var space = await app.AddSpace(team, teamRole: "reader");
        var hidden = await app.AddSpace(team, teamRole: "none");
        var member = await app.AddTeamMember(team);
        var owner = await app.AddTeamMember(team, isOwner: true);

        var changes = new { name = "Changed", team, teamRole = "writer" };
        Assert.Equal(403, await member.GetStatus(HttpMethod.Put, $"/api/spaces/{space}", changes));
        Assert.Equal(403, await member.GetStatus(HttpMethod.Put, $"/api/teams/{team}", new { name = "Changed" }));
        Assert.Equal(403, await member.GetStatus(HttpMethod.Post, $"/api/teams/{team}/invites", new { isOwner = true }));
        Assert.Equal(403, await member.GetStatus(HttpMethod.Post, $"/api/teams/{team}/members", new { member.Email, isOwner = true }));

        await owner.Put($"/api/spaces/{space}", changes);
        await owner.Put($"/api/teams/{team}", new { name = "Changed" });
        await owner.Post($"/api/teams/{team}/members", new { member.Email, isOwner = true });
        Assert.Equal(404, await owner.GetStatus(HttpMethod.Get, $"/api/spaces/{hidden}/notes"));
    }

    [Fact]
    public async Task A_guest_sees_the_team_and_only_their_space()
    {
        var team = await app.AddTeam();
        var space = await app.AddSpace(team);
        await app.AddSpace(team);
        var guest = await app.AddUser();
        await app.SetMember(space, guest, "reader");

        var teams = await guest.Get("/api/teams");
        var seenTeam = teams.EnumerateArray().Single(item => item.GetText("slug") == team);
        Assert.False(seenTeam.GetProperty("isMember").GetBoolean());

        var spaces = await guest.Get("/api/spaces");
        Assert.Equal([space], spaces.GetFromEach("slug"));
        Assert.Equal(404, await guest.GetStatus(HttpMethod.Get, $"/api/teams/{team}/members"));
        Assert.Equal(404, await guest.GetStatus(HttpMethod.Post, "/api/spaces", new { name = "x", slug = "x", team }));
    }

    [Fact]
    public async Task Only_administrators_add_teams_and_see_all()
    {
        var user = await app.AddUser();
        Assert.Equal(403, await user.GetStatus(HttpMethod.Post, "/api/teams", new { name = "x", slug = "x" }));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Get, "/api/teams/all"));

        var team = await app.AddTeam();
        await app.AddSpace(team);
        var allTeams = await app.Admin.Get("/api/teams/all");
        var addedTeam = allTeams.EnumerateArray().Single(item => item.GetText("slug") == team);
        Assert.Equal(1, addedTeam.GetProperty("members").GetInt32());
        Assert.Equal(1, addedTeam.GetProperty("spaces").GetInt32());
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Post, "/api/teams", new { name = "The same", slug = team }));
    }

    [Fact]
    public async Task An_administrator_manages_every_team_without_seeing_its_pages()
    {
        var team = await app.AddTeam();
        var owner = await app.AddTeamMember(team, isOwner: true);
        await owner.Post("/api/spaces", new { name = "Theirs", slug = "theirs", team });
        await app.Admin.Delete($"/api/teams/{team}/members/{await GetUserId(app.Admin)}");

        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, "/api/spaces/theirs/notes"));
        var members = await app.Admin.Get($"/api/teams/{team}/members");
        Assert.Equal([owner.Name], members.GetFromEach("name"));
    }

    [Fact]
    public async Task Whoever_is_taken_out_loses_all_spaces_and_none_is_left_without_an_owner()
    {
        var team = await app.AddTeam();
        var shared = await app.AddSpace(team);
        var member = await app.AddTeamMember(team);
        await app.SetMember(shared, member, "writer");
        await member.Post("/api/spaces", new { name = "Notes", slug = "notes-of-member", team, teamRole = "none" });

        var membership = $"/api/teams/{team}/members/{await GetUserId(member)}";
        Assert.Equal(400, await member.GetStatus(HttpMethod.Delete, membership));

        await app.Admin.Delete(membership);
        var spaces = await member.Get("/api/spaces");
        Assert.Equal(0, spaces.GetArrayLength());
        await app.Admin.SaveNote("notes-of-member", "a.md", "Someone has to look after it.");
    }

    [Fact]
    public async Task The_spaces_of_whoever_leaves_go_to_the_owners_of_the_team()
    {
        var team = await app.AddTeam();
        await app.Admin.Delete($"/api/teams/{team}/members/{await GetUserId(app.Admin)}");
        var founder = await app.AddTeamMember(team, isOwner: true);
        await founder.Post("/api/spaces", new { name = "Handbook", slug = "handbook", team, teamRole = "reader" });
        var membership = $"/api/teams/{team}/members/{await GetUserId(founder)}";
        Assert.Equal(400, await founder.GetStatus(HttpMethod.Delete, membership));

        var newOwner = await app.AddTeamMember(team, isOwner: true);
        var member = await app.AddTeamMember(team);
        await founder.Post($"/api/teams/{team}/members", new { founder.Email, isOwner = false });
        await founder.Delete(membership);
        Assert.Equal(404, await founder.GetStatus(HttpMethod.Get, "/api/spaces/handbook/notes"));

        // The new owner keeps access when the space is hidden from the team.
        await newOwner.Put("/api/spaces/handbook", new { name = "Handbook", team, teamRole = "none" });
        await newOwner.SaveNote("handbook", "a.md", "text");
        Assert.Equal(404, await member.GetStatus(HttpMethod.Get, "/api/spaces/handbook/notes"));
        Assert.Equal(400, await newOwner.GetStatus(HttpMethod.Delete, $"/api/teams/{team}/members/{await GetUserId(newOwner)}"));
    }

    [Fact]
    public async Task A_space_can_move_to_another_team()
    {
        var team = await app.AddTeam();
        var newTeam = await app.AddTeam();
        var space = await app.AddSpace(team);
        var member = await app.AddTeamMember(team);
        var newMember = await app.AddTeamMember(newTeam);

        await app.Admin.Put($"/api/spaces/{space}", new { name = "Moved", team = newTeam, teamRole = "reader" });
        Assert.Equal(404, await member.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/notes"));
        await newMember.Get($"/api/spaces/{space}/notes");

        // A space can't move to a team without its owner.
        await app.SetMember(space, newMember, "owner");
        Assert.Equal(404, await newMember.GetStatus(HttpMethod.Put, $"/api/spaces/{space}", new { name = "x", team, teamRole = "reader" }));
    }

    [Fact]
    public async Task Search_and_home_can_be_of_one_team()
    {
        var team = await app.AddTeam();
        var otherTeam = await app.AddTeam();
        var space = await app.AddSpace(team);
        var otherSpace = await app.AddSpace(otherTeam);
        await app.Admin.SaveNote(space, "a.md", "# Platypus");
        await app.Admin.SaveNote(otherSpace, "b.md", "# Platypus");

        var results = await app.Admin.Get($"/api/search?words=platypus&team={team}");
        Assert.Equal([space], results.GetFromEach("space"));
        var allResults = await app.Admin.Get("/api/search?words=platypus");
        Assert.Equal(2, allResults.GetArrayLength());

        var home = await app.Admin.Get($"/api/home?team={otherTeam}");
        Assert.Equal([otherSpace], home.GetProperty("spaces").GetFromEach("space"));
        Assert.Equal([otherSpace], home.GetProperty("changes").GetFromEach("space"));
    }

    [Fact]
    public async Task Only_a_team_without_spaces_can_be_deleted()
    {
        var team = await app.AddTeam();
        var space = await app.AddSpace(team);
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Delete, $"/api/teams/{team}"));

        await app.Admin.Delete($"/api/spaces/{space}");
        await app.Admin.Delete($"/api/teams/{team}");
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/teams/{team}/members"));
    }

    [Fact]
    public async Task An_access_token_can_not_change_teams()
    {
        var response = await app.Admin.Post("/api/tokens", new { name = "script", canWrite = true });
        var script = app.CreateTokenUser(response.GetText("token"));
        Assert.Equal(403, await script.GetStatus(HttpMethod.Post, "/api/teams", new { name = "x", slug = "x" }));
        Assert.Equal(403, await script.GetStatus(HttpMethod.Post, $"/api/teams/{TestApp.Team}/invites", new { isOwner = true }));
        Assert.Equal(403, await script.GetStatus(HttpMethod.Get, $"/api/teams/{TestApp.Team}/members"));
    }

    [Fact]
    public async Task Personal_spaces_are_only_for_one_person()
    {
        var team = await app.AddTeam();
        var member = await app.AddTeamMember(team, isOwner: true);
        var personalTeam = await member.Post("/api/teams/personal", new { });
        var slug = personalTeam.GetText("slug");
        var sameTeam = await member.Post("/api/teams/personal", new { });
        Assert.Equal(slug, sameTeam.GetText("slug"));

        var spaces = await member.Get("/api/spaces");
        var notes = Assert.Single(spaces.EnumerateArray(), item => item.GetText("team") == slug).GetText("slug");
        await member.SaveNote(notes, "a.md", "# Armadillo");
        var added = await member.Post("/api/spaces", new { name = "Diary", slug = "diary", team = slug });
        Assert.StartsWith("diary-", added.GetText("slug"));

        // Neither another owner of the same team nor an administrator.
        await app.Admin.Post($"/api/teams/{team}/members", new { app.Admin.Email, isOwner = true });
        foreach (var path in new[] { $"/api/spaces/{notes}", $"/api/spaces/{notes}/notes/a.md", $"/api/teams/{slug}", $"/api/teams/{slug}/members" })
        {
            Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, path));
        }

        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, $"/api/teams/{slug}/members", new { app.Admin.Email, isOwner = true }));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, $"/api/teams/{slug}/invites", new { isOwner = true }));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, "/api/spaces", new { name = "x", slug = "x", team = slug }));
        var results = await app.Admin.Get("/api/search?words=armadillo");
        Assert.Equal(0, results.GetArrayLength());
        var allTeams = await app.Admin.Get("/api/teams/all");
        Assert.DoesNotContain(slug, allTeams.GetFromEach("slug"));
    }

    [Fact]
    public async Task A_personal_space_has_no_members_sites_or_repositories()
    {
        var member = await app.AddTeamMember(TestApp.Team);
        var personalTeam = await member.Post("/api/teams/personal", new { });
        var slug = personalTeam.GetText("slug");
        var added = await member.Post("/api/spaces", new { name = "Diary", slug = "diary", team = slug });
        var space = added.GetText("slug");

        Assert.Equal(400, await member.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/members", new { app.Admin.Email, role = "reader" }));
        Assert.Equal(400, await member.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/invites", new { role = "reader" }));
        var site = new { slug = "diary", folder = "", target = "", isPublic = true, settings = new { title = "Diary" } };
        Assert.Equal(400, await member.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/sites", site));
        Assert.Equal(404, await member.GetStatus(HttpMethod.Put, $"/api/teams/{slug}", new { name = "Mine" }));
        Assert.Equal(404, await member.GetStatus(HttpMethod.Delete, $"/api/teams/{slug}/members/{await GetUserId(member)}"));
    }

    [Fact]
    public async Task A_personal_space_can_move_to_a_team_but_not_back()
    {
        var member = await app.AddTeamMember(TestApp.Team);
        var colleague = await app.AddTeamMember(TestApp.Team);
        var personalTeam = await member.Post("/api/teams/personal", new { });
        var added = await member.Post("/api/spaces", new { name = "Plan", slug = "plan", team = personalTeam.GetText("slug") });
        var space = $"/api/spaces/{added.GetText("slug")}";
        Assert.Equal(404, await colleague.GetStatus(HttpMethod.Get, space));

        await member.Put(space, new { name = "Plan", team = TestApp.Team, teamRole = "reader" });
        await colleague.Get(space);
        var back = new { name = "Plan", team = personalTeam.GetText("slug"), teamRole = "reader" };
        Assert.Equal(400, await member.GetStatus(HttpMethod.Put, space, back));
    }

    [Fact]
    public async Task A_guest_and_an_access_token_can_not_add_personal_spaces()
    {
        var space = await app.AddSpace();
        var invite = await app.Admin.Post($"/api/spaces/{space}/invites", new { role = "reader" });
        var guest = app.CreateVisitor();
        await guest.Post("/api/accounts", new { name = "Guest", email = "guest@example.com", password = TestApp.Password, invite = invite.GetText("invite") });
        Assert.Equal(403, await guest.GetStatus(HttpMethod.Post, "/api/teams/personal", new { }));

        var response = await app.Admin.Post("/api/tokens", new { name = "script", canWrite = true });
        var script = app.CreateTokenUser(response.GetText("token"));
        Assert.Equal(403, await script.GetStatus(HttpMethod.Post, "/api/teams/personal", new { }));
    }

    private static async Task<string> GetUserId(TestUser user)
    {
        var me = await user.Get("/api/me");

        return me.GetProperty("user").GetText("userId");
    }
}
