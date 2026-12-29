using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Server.GitSync;

namespace Server.Tests.GitSync;

public sealed class GitBranchTests(GitTestApp app) : IClassFixture<GitTestApp>
{
    private async Task<string> OpenBranch(ConnectedSpace connected, string name, bool isNew = false)
    {
        await app.Admin.Post($"/api/spaces/{connected.Space}/git/{connected.ConnectionId}/branches", new { name, isNew });
        var branch = await app.WaitForSync(connected.Space, name);
        Assert.Equal("", branch.GetText("error"));

        return branch.GetText("space");
    }

    [Fact]
    public async Task The_main_branch_can_have_any_name()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        repository.RunAtHost("branch", "-m", "main", "master");
        var space = await app.AddSpace();
        var connections = $"/api/spaces/{space}/git";

        await app.Admin.Post(connections, new { folder = "docs", address = app.GetAddress(repository) });
        var master = await app.WaitForSync(space, "master");
        Assert.Equal("# A", await app.Admin.GetNoteText(space, "docs/a.md"));

        await app.Admin.SaveNote(space, "docs/a.md", "# Changed", baseVersion: 1);
        await app.WaitForSync(space, "master");
        Assert.Equal("# Changed", repository.Read("a.md", "master"));

        // A new branch starts at the main branch.
        await app.Admin.Post($"{connections}/{master.GetText("id")}/branches", new { name = "proposal", isNew = true });
        var proposal = await app.WaitForSync(space, "proposal");
        Assert.Equal("# Changed", await app.Admin.GetNoteText(proposal.GetText("space"), "docs/a.md"));

        await app.Admin.Send(HttpMethod.Put, $"{connections}/{master.GetText("id")}", new { isMainReadOnly = true });
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Delete, $"/api/spaces/{space}/notes/docs/a.md"));
    }

    [Fact]
    public async Task Another_branch_has_its_own_pages_and_the_rights_of_the_space()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B" });
        repository.Push("Version 2", new Dictionary<string, string?> { ["a.md"] = "# Zanzibar" }, branch: "v2");
        var connected = await app.Connect(repository);
        var hiddenSpace = await OpenBranch(connected, "v2");

        Assert.Equal("# Zanzibar", await app.Admin.GetNoteText(hiddenSpace, "docs/a.md"));
        Assert.Equal("# A", await connected.GetText("docs/a.md"));

        // Lists leave out the hidden space, and only a search in it finds its pages.
        Assert.DoesNotContain(hiddenSpace, (await app.Admin.Get("/api/spaces")).GetFromEach("slug"));
        Assert.Empty((await app.Admin.Get("/api/search?words=zanzibar")).EnumerateArray());
        Assert.Single((await app.Admin.Get($"/api/search?words=zanzibar&space={hiddenSpace}")).EnumerateArray());
        Assert.Equal(connected.Space, (await app.Admin.Get($"/api/spaces/{hiddenSpace}")).GetText("parent"));

        var stranger = await app.AddUser();
        Assert.Equal(404, await stranger.GetStatus(HttpMethod.Get, $"/api/spaces/{hiddenSpace}/notes"));
        await app.SetMember(connected.Space, stranger, "reader");
        Assert.Equal("# Zanzibar", await stranger.GetNoteText(hiddenSpace, "docs/a.md"));
        Assert.Equal(403, await stranger.GetStatus(HttpMethod.Put, $"/api/spaces/{hiddenSpace}/notes/docs/a.md", new { text = "x", baseVersion = 1 }));

        // A hidden space has no settings of its own, and only pages of the repository.
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Delete, $"/api/spaces/{hiddenSpace}"));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Put, $"/api/spaces/{hiddenSpace}/notes/elsewhere.md", new { text = "x", baseVersion = 0 }));
    }

    [Fact]
    public async Task On_a_branch_the_search_finds_its_pages_instead_of_the_main_ones()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# Wombat\n\nmain", ["b.md"] = "# Wombat only on main" });
        repository.Push("Next", new Dictionary<string, string?> { ["a.md"] = "# Wombat\n\nnext", ["b.md"] = null }, branch: "next");
        var connected = await app.Connect(repository);
        var hiddenSpace = await OpenBranch(connected, "next");
        await app.Admin.SaveNote(connected.Space, "overview.md", "# Wombat overview");

        var results = await app.Admin.Get($"/api/search?words=wombat&team={GitTestApp.Team}&branch={hiddenSpace}");

        var places = results.EnumerateArray().Select(result => $"{result.GetText("space")} {result.GetText("path")} {result.GetText("branch")}");
        Assert.Equal([$"{connected.Space} overview.md ", $"{hiddenSpace} docs/a.md next"], places.Order(StringComparer.Ordinal));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Get, $"/api/search?words=wombat&branch={connected.Space}"));

        var folderResults = await app.Admin.Get($"/api/search?words=wombat&space={connected.Space}&folder=docs&branch={hiddenSpace}");
        Assert.Equal([hiddenSpace], folderResults.GetFromEach("space"));

        var otherSpace = await app.AddSpace();
        await app.Admin.SaveNote(otherSpace, "a.md", "# Wombat");
        var otherResults = await app.Admin.Get($"/api/search?words=wombat&space={otherSpace}&branch={hiddenSpace}");
        Assert.Equal([otherSpace], otherResults.GetFromEach("space"));
    }

    [Fact]
    public async Task A_change_on_a_branch_is_committed_to_that_branch()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var hiddenSpace = await OpenBranch(connected, "feature/docs", isNew: true);
        await app.Admin.SaveNote(hiddenSpace, "docs/a.md", "# On the branch", baseVersion: 1);
        await app.WaitForSync(hiddenSpace, "feature/docs");

        Assert.Equal("# On the branch", repository.Read("a.md", "feature/docs"));
        Assert.Equal("# A", repository.Read("a.md"));
        Assert.Equal("# A", await connected.GetText("docs/a.md"));
    }

    [Fact]
    public async Task Each_branch_can_have_a_site_of_its_own()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["README.md"] = "# Version 2\n\n![Plan](img/plan.png)", ["img/plan.png"] = "new plan" });
        repository.Push("Old", new Dictionary<string, string?> { ["README.md"] = "# Version 1", ["img/plan.png"] = null }, branch: "v1");
        var connected = await app.Connect(repository);
        var hiddenSpace = await OpenBranch(connected, "v1");

        foreach (var (space, slug, isPublic) in new[] { (connected.Space, "docs-v2", true), (hiddenSpace, "docs-v1", true), (hiddenSpace, "docs-v1-private", false) })
        {
            var body = new { folder = "docs", slug, settings = new { title = slug }, isPublic, target = "", generator = "Tiny" };
            var site = await app.Admin.Post($"/api/spaces/{space}/sites", body);
            await app.WaitUntilBuilt(space, site.GetText("id"));
        }

        var visitor = app.CreateVisitor();
        Assert.Contains("Version 2", Encoding.UTF8.GetString(await visitor.Download("/sites/docs-v2/")));
        Assert.Contains("Version 1", Encoding.UTF8.GetString(await visitor.Download("/sites/docs-v1/")));
        Assert.Equal("new plan"u8.ToArray(), await visitor.Download("/sites/docs-v2/_assets/img/plan.png"));

        // Members of the space can see a private site of a branch.
        Assert.Contains("Version 1", Encoding.UTF8.GetString(await app.Admin.Download("/sites/docs-v1-private/")));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, "/sites/docs-v1-private/"));
        Assert.Equal(404, await (await app.AddUser()).GetStatus(HttpMethod.Get, "/sites/docs-v1-private/"));

        // A branch with a site can't be closed, and isn't closed when unused.
        var branch = await app.WaitForSync(connected.Space, "v1");
        var address = $"/api/spaces/{connected.Space}/git/branches/{branch.GetText("branchId")}";
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Delete, address));
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Delete, $"/api/spaces/{connected.Space}/git/{connected.ConnectionId}"));
    }

    [Fact]
    public async Task When_the_connected_folder_moves_everything_follows()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A\n\n![Plan](plan.png)", ["plan.png"] = "a picture" });
        var connected = await app.Connect(repository);
        var hiddenSpace = await OpenBranch(connected, "next", isNew: true);

        await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from = "docs", to = "teams/backend" });
        await connected.WaitForSync();
        Assert.Equal(["Start"], connected.GetCommitMessages());
        Assert.Equal(["teams/backend/a.md"], (await app.Admin.Get($"/api/spaces/{hiddenSpace}/notes")).GetFromEach("path"));
        repository.Push("Change", "a.md", "# Changed");
        await connected.Fetch();
        Assert.Equal("# Changed", await connected.GetText("teams/backend/a.md"));

        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Delete, $"/api/spaces/{connected.Space}/notes/teams"));
    }

    [Fact]
    public async Task After_disconnecting_the_pages_stay_and_the_branches_are_gone()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var hiddenSpace = await OpenBranch(connected, "next", isNew: true);

        await app.Admin.Delete($"/api/spaces/{connected.Space}/git/{connected.ConnectionId}");

        Assert.Equal(["docs/a.md"], await connected.GetPaths());
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{hiddenSpace}/notes"));
        Assert.Empty((await app.Admin.Get($"/api/spaces/{connected.Space}/git")).EnumerateArray());
        await app.Admin.Delete($"/api/spaces/{connected.Space}/notes/docs");
    }

    [Fact]
    public async Task A_space_takes_its_branches_with_it()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        await app.Admin.Post($"/api/spaces/{connected.Space}/git/{connected.ConnectionId}/branches", new { name = "next", isNew = true });
        var branch = await app.WaitForSync(connected.Space, "next");

        await app.Admin.Delete($"/api/spaces/{connected.Space}");

        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{branch.GetText("space")}/notes"));
    }

    [Fact]
    public async Task A_branch_that_nobody_opens_is_closed_unless_a_page_is_not_in_git()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var unusedSpace = await OpenBranch(connected, "unused", isNew: true);
        var changedSpace = await OpenBranch(connected, "changed", isNew: true);
        await using var pause = await connected.PauseSync();
        await app.Admin.SaveNote(changedSpace, "docs/a.md", "# Changed", baseVersion: 1);

        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<GitConnectionService>().CloseUnusedBranchesAsync(TimeSpan.Zero);

        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{unusedSpace}/notes"));
        Assert.Equal("# Changed", await app.Admin.GetNoteText(changedSpace, "docs/a.md"));
        Assert.Equal(["docs/a.md"], await connected.GetPaths());
    }

    [Fact]
    public async Task Only_repositories_from_the_settings_can_be_connected()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "used/page.md", "# Page");
        string[] refusedAddresses =
        [
            "https://git.example.com/other-company/project",
            "http://localhost/admin",
            app.HostAddress + "-2/project",
            app.HostAddress + "/../secrets",
            app.HostAddress + "/%2e%2e/secrets",
            app.HostAddress + "/missing",
            "ext::sh -c whoami",
        ];
        foreach (var address in refusedAddresses)
        {
            var status = await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/git", new { folder = "docs", address });
            Assert.True(status == 400, $"{address} returned {status}.");
        }

        var good = app.GetAddress(repository) + ".git/";
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/git", new { folder = "docs", address = good, branch = "--upload-pack=x" }));
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/git", new { folder = "used", address = good }));
        await app.Admin.Post($"/api/spaces/{space}/git", new { folder = "docs", address = good });
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/git", new { folder = "docs/inner", address = good }));
        await app.WaitForSync(space, "main");
        Assert.Equal("# A", await app.Admin.GetNoteText(space, "docs/a.md"));

        // Another team can't use the token of the first team, even with a space that was moved to it.
        await app.Admin.Put($"/api/spaces/{space}", new { name = space, team = await app.AddTeam(), teamRole = "writer" });
        var connection = (await app.Admin.Get($"/api/spaces/{space}/git"))[0];
        await app.Admin.Post($"/api/spaces/{space}/git/branches/{connection.GetProperty("branches")[0].GetText("id")}/fetch", new { });
        Assert.Contains("no longer allows", (await app.WaitForSync(space, "main")).GetText("error"));
    }
}
