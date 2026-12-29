using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Server.Shared;

namespace Server.Tests;

public sealed class ShareLinkTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly byte[] Picture = [1, 2, 3];

    [Fact]
    public async Task A_shared_page_opens_without_an_account_and_shows_nothing_else()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "Bank/Offers/offer.md", "# Offer\n\n![Plan](_assets/plan.png)");
        await app.Admin.SaveNote(space, "Bank/Offers/margins.md", "# Margins\n\n![Secret](_assets/secret.png)");
        await app.Admin.Post($"/api/spaces/{space}/files/Bank/Offers/_assets/plan.png", Picture);
        await app.Admin.Post($"/api/spaces/{space}/files/Bank/Offers/_assets/secret.png", Picture);
        var shared = await Share(space, "Bank/Offers/offer.md");

        var visitor = app.CreateVisitor();
        var content = await visitor.Get(shared);
        Assert.Equal("*/*/offer.md", content.GetText("path"));
        Assert.Equal(["*/*/offer.md"], content.GetProperty("notes").GetFromEach("path"));
        Assert.DoesNotContain("Bank", content.ToString());

        var note = await visitor.Get($"{shared}/notes/*/*/offer.md");
        Assert.StartsWith("# Offer", note.GetText("text"));
        Assert.Equal(Picture, await visitor.Download($"{shared}/files/*/*/_assets/plan.png"));

        string[] otherAddresses =
        [
            "notes/*/*/margins.md", "notes/Bank/Offers/margins.md", "notes/*/*/offer.md/x.md", "notes/*/*/OFFER.md",
            "files/*/*/_assets/secret.png", "files/Bank/Offers/_assets/secret.png",
        ];
        foreach (var address in otherAddresses)
        {
            Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/{address}"));
        }
    }

    [Fact]
    public async Task A_shared_folder_shows_its_pages_and_the_files_that_they_use()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "guides/index.md", "# Guides");
        await app.Admin.SaveNote(space, "guides/deep/setup.md", "# Setup\n\n![Logo](../../_assets/logo.png)");
        await app.Admin.SaveNote(space, "guides-internal/salaries.md", "# Salaries");
        await app.Admin.SaveNote(space, "other.md", "# Other\n\n![Chart](_assets/chart.png)");
        await app.Admin.Post($"/api/spaces/{space}/files/_assets/logo.png", Picture);
        await app.Admin.Post($"/api/spaces/{space}/files/_assets/chart.png", Picture);
        var shared = await Share(space, "guides");

        var visitor = app.CreateVisitor();
        var content = await visitor.Get(shared);
        Assert.Equal(["guides/deep/setup.md", "guides/index.md"], content.GetProperty("notes").GetFromEach("path").Order(StringComparer.Ordinal));
        Assert.Equal(Picture, await visitor.Download($"{shared}/files/_assets/logo.png"));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/files/_assets/chart.png"));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/notes/other.md"));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/notes/guides-internal/salaries.md"));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/notes/guides/%2E%2E/other.md"));
    }

    [Fact]
    public async Task A_shared_space_shows_all_current_pages()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "# A");
        await app.Admin.SaveNote(space, "deleted.md", "# Deleted");
        var shared = await Share(space, "");
        await app.Admin.Delete($"/api/spaces/{space}/notes/deleted.md");
        await app.Admin.SaveNote(space, "a.md", "# A, changed", baseVersion: 1);

        var visitor = app.CreateVisitor();
        var content = await visitor.Get(shared);
        Assert.Equal(space, content.GetText("name"));
        Assert.Equal(["A, changed"], content.GetProperty("notes").GetFromEach("title"));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/notes/deleted.md"));
    }

    [Fact]
    public async Task Removed_expired_and_wrong_links_do_not_open()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "# A");
        var visitor = app.CreateVisitor();

        var link = await AddLink(app.Admin, space, "a.md", hours: 1);
        var shared = GetAddress(link);
        Assert.Equal(200, await visitor.GetStatus(HttpMethod.Get, shared));
        await RunSql("update share_links set expires_at = now() - interval '1 second' where id = @id", new { id = link.GetProperty("id").GetGuid() });
        await AssertDoesNotOpen(visitor, shared);
        Assert.Empty((await app.Admin.Get($"/api/spaces/{space}/share-links")).EnumerateArray());

        link = await AddLink(app.Admin, space, "a.md");
        await app.Admin.Delete($"/api/spaces/{space}/share-links/{link.GetText("id")}");
        await AssertDoesNotOpen(visitor, GetAddress(link));

        await AssertDoesNotOpen(visitor, "/api/shared/wrong");
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/share-links", new { path = "a.md", hours = 0 }));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/share-links", new { path = "missing" }));
    }

    [Fact]
    public async Task Only_people_who_can_write_manage_links()
    {
        var space = await app.AddSpace(teamRole: "none");
        await app.Admin.SaveNote(space, "a.md", "# A");
        var writer = await app.AddUser();
        var reader = await app.AddUser();
        await app.SetMember(space, writer, "writer");
        await app.SetMember(space, reader, "reader");
        var links = $"/api/spaces/{space}/share-links";

        var link = await AddLink(writer, space, "a.md");
        Assert.Equal([writer.Name], (await app.Admin.Get(links)).GetFromEach("author"));

        Assert.Equal(403, await reader.GetStatus(HttpMethod.Get, links));
        Assert.Equal(403, await reader.GetStatus(HttpMethod.Post, links, new { path = "a.md" }));
        Assert.Equal(403, await reader.GetStatus(HttpMethod.Delete, $"{links}/{link.GetText("id")}"));

        var token = await app.Admin.Post("/api/tokens", new { name = "Agent", canWrite = true });
        var agent = app.CreateTokenUser(token.GetText("token"));
        Assert.Equal(403, await agent.GetStatus(HttpMethod.Get, links));
        Assert.Equal(403, await agent.GetStatus(HttpMethod.Post, links, new { path = "a.md" }));

        // The link of another space can't be removed through a space of one's own.
        var otherSpace = await app.AddSpace();
        await app.Admin.Delete($"/api/spaces/{otherSpace}/share-links/{link.GetText("id")}");
        Assert.Equal(200, await app.CreateVisitor().GetStatus(HttpMethod.Get, GetAddress(link)));
    }

    [Fact]
    public async Task A_link_stops_working_when_its_author_can_no_longer_write()
    {
        var space = await app.AddSpace(teamRole: "none");
        await app.Admin.SaveNote(space, "a.md", "# A");
        var author = await app.AddUser();
        await app.SetMember(space, author, "writer");
        var shared = GetAddress(await AddLink(author, space, "a.md"));
        var visitor = app.CreateVisitor();
        Assert.Equal(200, await visitor.GetStatus(HttpMethod.Get, shared));

        await app.SetMember(space, author, "reader");
        await AssertDoesNotOpen(visitor, shared);
        Assert.Equal(["False"], (await app.Admin.Get($"/api/spaces/{space}/share-links")).GetFromEach("isWorking"));

        await app.SetMember(space, author, "writer");
        Assert.Equal(200, await visitor.GetStatus(HttpMethod.Get, shared));
        await RunSql("update users set disabled_at = now() where email = @Email", new { author.Email });
        await AssertDoesNotOpen(visitor, shared);
    }

    [Fact]
    public async Task A_page_of_a_personal_space_can_be_shared()
    {
        var user = await app.AddTeamMember(TestApp.Team);
        var team = await user.Post("/api/teams/personal", new { });
        var spaces = (await user.Get("/api/spaces")).EnumerateArray();
        var space = spaces.Single(space => space.GetText("team") == team.GetText("slug")).GetText("slug");
        await user.SaveNote(space, "a.md", "# A");
        await user.SaveNote(space, "private.md", "# Private");

        var shared = GetAddress(await AddLink(user, space, "a.md"));

        var visitor = app.CreateVisitor();
        Assert.Equal(["a.md"], (await visitor.Get(shared)).GetProperty("notes").GetFromEach("path"));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{shared}/notes/private.md"));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/share-links"));
    }

    [Fact]
    public async Task Links_follow_moved_pages_and_end_with_deleted_ones()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "drafts/plan.md", "# Plan");
        await app.Admin.SaveNote(space, "drafts-old/x.md", "# X");
        var page = await Share(space, "drafts/plan.md");
        var folder = await Share(space, "drafts");
        var otherFolder = await Share(space, "drafts-old");
        var visitor = app.CreateVisitor();

        await app.Admin.Post($"/api/spaces/{space}/move", new { from = "drafts", to = "projects/plans" });
        Assert.Equal(["*/*/plan.md"], (await visitor.Get(page)).GetProperty("notes").GetFromEach("path"));
        Assert.Equal(["*/plans/plan.md"], (await visitor.Get(folder)).GetProperty("notes").GetFromEach("path"));
        Assert.Equal(["drafts-old/x.md"], (await visitor.Get(otherFolder)).GetProperty("notes").GetFromEach("path"));

        await app.Admin.Post($"/api/spaces/{space}/move", new { from = "projects/plans/plan.md", to = "plan.md" });
        Assert.Equal(["plan.md"], (await visitor.Get(page)).GetProperty("notes").GetFromEach("path"));
        await app.Admin.SaveNote(space, "projects/plans/salaries.md", "# Salaries");
        await AssertDoesNotOpen(visitor, folder);

        await app.Admin.Delete($"/api/spaces/{space}/notes/plan.md");
        await app.Admin.SaveNote(space, "plan.md", "# Another plan");
        await AssertDoesNotOpen(visitor, page);
    }

    [Fact]
    public async Task Search_engines_must_not_list_shared_pages()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "# A");
        var shared = await Share(space, "a.md");

        foreach (var address in new[] { shared, "/shared/x/a.md" })
        {
            using var response = await app.CreateVisitor().Send(HttpMethod.Get, address);
            Assert.Equal("noindex", response.Headers.GetValues("X-Robots-Tag").Single());
        }
    }

    /// <summary>Returns the address of the link in the API.</summary>
    private async Task<string> Share(string space, string path)
    {
        return GetAddress(await AddLink(app.Admin, space, path));
    }

    private static Task<JsonElement> AddLink(TestUser user, string space, string path, int? hours = null)
    {
        return user.Post($"/api/spaces/{space}/share-links", new { path, hours });
    }

    private static string GetAddress(JsonElement link)
    {
        return $"/api/shared/{link.GetText("secret")}";
    }

    private static async Task AssertDoesNotOpen(TestUser visitor, string address)
    {
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, address));
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, $"{address}/notes/a.md"));
    }

    private async Task RunSql(string sql, object parameters)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<Database>().ExecuteAsync(sql, parameters);
    }
}
