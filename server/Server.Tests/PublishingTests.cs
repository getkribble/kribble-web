using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Server.Files;

namespace Server.Tests;

/// <summary>Has two publish targets: www for all spaces, and private for a space that doesn't exist.</summary>
public sealed class PublishingTestApp : TestApp
{
    public string TargetFolder { get; } = Directory.CreateTempSubdirectory("sites-").FullName;

    public PublishingTestApp(PostgresFixture postgres) : base(postgres)
    {
        ExtraSettings["Targets:0:Name"] = "www";
        ExtraSettings["Targets:0:Kind"] = "Folder";
        ExtraSettings["Targets:0:Folder"] = TargetFolder;
        ExtraSettings["Targets:0:Address"] = "https://example.com/docs/{site}/";
        ExtraSettings["Targets:0:Spaces:0"] = "*";
        ExtraSettings["Targets:1:Name"] = "private";
        ExtraSettings["Targets:1:Kind"] = "Folder";
        ExtraSettings["Targets:1:Folder"] = TargetFolder;
        ExtraSettings["Targets:1:Address"] = "https://example.com/{site}/";
        ExtraSettings["Targets:1:Spaces:0"] = "someone-else";
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Directory.Delete(TargetFolder, recursive: true);
    }
}

public sealed class PublishingTests(PublishingTestApp app) : IClassFixture<PublishingTestApp>
{
    [Fact]
    public async Task A_site_is_published_to_a_folder_and_removed_again()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "index.md", "# Home\n\n[Guide](guide.md)");
        await app.Admin.SaveNote(space, "guide.md", "# Guide\n\n![Plan](_assets/plan.png)");
        await app.Admin.Put($"/api/spaces/{space}/files/_assets/plan.png", "a picture"u8.ToArray());
        await app.Admin.Put($"/api/spaces/{space}/files/_assets/salaries.xlsx", "secret"u8.ToArray());
        var sites = $"/api/spaces/{space}/sites";
        var indexFile = Path.Combine(app.TargetFolder, "outside/index.html");

        var addedSite = await app.Admin.Post(sites, CreateRequest("outside", "www"));
        var id = addedSite.GetText("id");
        var site = await app.WaitUntilBuilt(space, id);
        Assert.Equal("https://example.com/docs/outside/", site.GetText("address"));
        var html = await File.ReadAllTextAsync(indexFile, TestContext.Current.CancellationToken);
        Assert.Contains("/docs/outside/guide", html);
        Assert.Contains("<meta property=\"og:image\" content=\"https://example.com/docs/outside/_previews/index.png\">", html);
        var sitemap = await File.ReadAllTextAsync(
            Path.Combine(app.TargetFolder, "outside/sitemap.xml"), TestContext.Current.CancellationToken);
        Assert.Contains("https://example.com/docs/outside/guide", sitemap);

        // Only files that a page links to are published.
        Assert.True(File.Exists(Path.Combine(app.TargetFolder, "outside/_assets/plan.png")));
        Assert.False(File.Exists(Path.Combine(app.TargetFolder, "outside/_assets/salaries.xlsx")));

        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, "/sites/outside/"));

        await app.Admin.Delete($"{sites}/{id}");
        Assert.False(File.Exists(indexFile));
        var remaining = await app.Admin.Get(sites);
        Assert.Empty(remaining.GetProperty("sites").EnumerateArray());
    }

    [Fact]
    public async Task A_space_publishes_only_to_its_own_targets()
    {
        var space = await app.AddSpace();
        var sites = $"/api/spaces/{space}/sites";
        var overview = await app.Admin.Get(sites);
        var targets = overview.GetProperty("targets").EnumerateArray().Select(target => target.GetString());
        Assert.Equal(["www"], targets);
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, sites, CreateRequest("a", "private")));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, sites, CreateRequest("a", "unknown")));

        // Only this server can check memberships, so a site on another target must be public.
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, sites, CreateRequest("a", "www", isPublic: false)));
    }

    [Fact]
    public async Task Members_see_that_a_site_is_being_built_and_then_the_site()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "index.md", "# Home");
        await app.Admin.SaveNote(space, "quests/a.md", "# A");
        var sites = $"/api/spaces/{space}/sites";
        object nav = new object[] { new { folder = "quests" }, new { text = "Us", link = "https://example.com" } };
        var request = new { folder = "", slug = "here", target = "", isPublic = false, settings = new { title = "Docs", nav } };
        var addedSite = await app.Admin.Post(sites, request);

        using (var response = await app.Admin.Send(HttpMethod.Get, "/sites/here/quests/a"))
        {
            // The build may already be finished.
            if (!response.IsSuccessStatusCode)
            {
                Assert.Equal(503, (int)response.StatusCode);
                Assert.Contains("being built", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            }
        }

        // A 404, which doesn't reveal that there is a site.
        var visitor = app.CreateVisitor();
        Assert.Equal(404, await visitor.GetStatus(HttpMethod.Get, "/sites/here/"));

        await app.WaitUntilBuilt(space, addedSite.GetText("id"));
        Assert.Equal(200, await app.Admin.GetStatus(HttpMethod.Get, "/sites/here/quests/a"));
    }

    [Fact]
    public async Task Every_site_counts_the_pages_that_changed_in_its_folder()
    {
        var space = await app.AddSpace();
        foreach (var path in new[] { "home.md", "guides/a.md", "guides/b.md", "guides/c.md", "guides/d.md" })
        {
            await app.Admin.SaveNote(space, path, "# Page");
        }

        await app.Admin.Delete($"/api/spaces/{space}/notes/guides/d.md");
        var sites = $"/api/spaces/{space}/sites";
        var wholeSite = await app.Admin.Post(sites, new { folder = "", slug = "whole", target = "", isPublic = false, settings = new { title = "Whole" } });
        var guideSite = await app.Admin.Post(sites, new { folder = "guides", slug = "guides-only", target = "", isPublic = false, settings = new { title = "Guides" } });
        var wholeId = wholeSite.GetText("id");
        var guideId = guideSite.GetText("id");
        await app.WaitUntilBuilt(space, wholeId);
        await app.WaitUntilBuilt(space, guideId);
        Assert.Equal((0, 0), await CountChanges());

        // A page that visitors never saw isn't a change.
        await app.Admin.SaveNote(space, "guides/new.md", "# New");
        Assert.Equal((1, 1), await CountChanges());
        await app.Admin.Delete($"/api/spaces/{space}/notes/guides/new.md");
        Assert.Equal((0, 0), await CountChanges());

        await app.Admin.SaveNote(space, "home.md", "# Changed", baseVersion: 1);
        Assert.Equal((1, 0), await CountChanges());
        await app.Admin.SaveNote(space, "guides/a.md", "# Changed", baseVersion: 1);
        await app.Admin.SaveNote(space, "guides/a.md", "# Changed twice", baseVersion: 2);
        Assert.Equal((2, 1), await CountChanges());
        await app.Admin.Post($"/api/spaces/{space}/move", new { from = "guides/b.md", to = "b.md" });
        Assert.Equal((3, 2), await CountChanges());
        await app.Admin.Delete($"/api/spaces/{space}/notes/guides/c.md");
        Assert.Equal((4, 3), await CountChanges());

        var trash = await app.Admin.Get($"/api/spaces/{space}/trash");
        var deletedBefore = trash.EnumerateArray().Single(page => page.GetText("path") == "guides/d.md");
        await app.Admin.Post($"/api/spaces/{space}/trash/{deletedBefore.GetText("id")}/restore", new { });
        Assert.Equal((5, 4), await CountChanges());

        await app.Admin.Post($"{sites}/{guideId}/build", new { });
        await app.WaitUntilBuilt(space, guideId);
        Assert.Equal((5, 0), await CountChanges());

        async Task<(int Whole, int Guides)> CountChanges()
        {
            var overview = await app.Admin.Get(sites);
            var changes = overview.GetProperty("sites").EnumerateArray()
                .ToDictionary(site => site.GetText("id"), site => site.GetProperty("unpublishedChanges").GetInt32());

            return (changes[wholeId], changes[guideId]);
        }
    }

    [Theory]
    [InlineData("""{ "text": "x", "link": "javascript:evil()" }""")]
    [InlineData("""{ "link": "https://example.com" }""")]
    [InlineData("""{ "folder": "../other" }""")]
    public async Task A_wrong_menu_entry_is_refused(string navItem)
    {
        var space = await app.AddSpace();
        var nav = new[] { JsonDocument.Parse(navItem).RootElement };
        var request = new { folder = "", slug = "wrong", target = "", isPublic = false, settings = new { title = "Docs", nav } };
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/sites", request));
    }

    [Fact]
    public async Task A_site_has_the_look_that_its_owner_chose()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "index.md", "# Home\n\nŐ");
        const string logo = "_assets/logo.svg";
        await app.Admin.Post($"/api/spaces/{space}/files/{logo}", "<svg/>"u8.ToArray());
        await app.Admin.Post($"/api/spaces/{space}/files/_assets/card.png", "png"u8.ToArray());
        await app.Admin.SaveNote(space, "guides/first.md", "# First");
        var sites = $"/api/spaces/{space}/sites";
        var settings = new
        {
            title = "Docs",
            logo,
            background = "#f0f0ff",
            headingFont = "sans",
            footer = "© <b>Us</b>",
            socialLinks = new[] { "https://github.com/us", "https://git.example.com" },
            landing = new
            {
                title = "Welcome",
                text = "See [the home](index.md).",
                picture = logo,
                cards = new[] { new { folder = "guides", description = "How to start", picture = "_assets/card.png" } },
            },
        };
        var request = new { folder = "", slug = "styled", target = "", isPublic = true, settings };
        var addedSite = await app.Admin.Post(sites, request);
        await app.WaitUntilBuilt(space, addedSite.GetText("id"));

        // No page links to the pictures, but the next build of the site needs them.
        var cleanupWorker = app.Services.GetRequiredService<CleanupWorker>();
        await cleanupWorker.CleanUpAsync(trashRetention: TimeSpan.FromDays(1), unusedFileRetention: TimeSpan.Zero);
        Assert.Equal(200, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/files/{logo}"));
        Assert.Equal(200, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/files/_assets/card.png"));

        var visitor = app.CreateVisitor();
        using var page = await visitor.Send(HttpMethod.Get, "/sites/styled/");
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("--site-background:#f0f0ff", html);
        Assert.Contains("© &lt;b&gt;Us&lt;/b&gt;", html);
        Assert.Contains("href=\"https://github.com/us\"", html);

        Assert.Contains("<h1>Welcome</h1>", html);
        Assert.Contains("href=\"/sites/styled/guides/first\"><img src=\"/sites/styled/_assets/site-card-1.png\"", html);
        using var card = await visitor.Send(HttpMethod.Get, "/sites/styled/_assets/site-card-1.png");
        Assert.Equal(200, (int)card.StatusCode);

        // The logo is an uploaded file, which must not run scripts on the server's address.
        using var logoResponse = await visitor.Send(HttpMethod.Get, "/sites/styled/_assets/site-logo.svg");
        Assert.Equal(200, (int)logoResponse.StatusCode);
        Assert.Contains("sandbox", logoResponse.Headers.GetValues("Content-Security-Policy").Single());

        using var markdown = await visitor.Send(HttpMethod.Get, "/sites/styled/guides/first.md");
        Assert.Equal("text/markdown; charset=utf-8", markdown.Content.Headers.ContentType!.ToString());
    }

    [Fact]
    public async Task A_site_without_its_own_icon_has_the_picture_of_the_team()
    {
        byte[] picture = [0x89, .. "PNG\r\n\u001a\n"u8, 0, 0, 0, 13, 1];
        var team = await app.AddTeam();
        await app.Admin.Put($"/api/teams/{team}/picture", picture);
        var space = await app.AddSpace(team);
        await app.Admin.SaveNote(space, "index.md", "# Home");
        var request = new { folder = "", slug = "team-icon", target = "", isPublic = false, settings = new { title = "Docs" } };
        var site = await app.Admin.Post($"/api/spaces/{space}/sites", request);
        await app.WaitUntilBuilt(space, site.GetText("id"));

        Assert.Equal(picture, await app.Admin.Download("/sites/team-icon/_assets/site-logo.png"));
    }

    [Theory]
    [InlineData("""{ "colour": "red;}body{display:none" }""")]
    [InlineData("""{ "background": "#333333" }""")]
    [InlineData("""{ "darkBackground": "#dddddd" }""")]
    [InlineData("""{ "headingFont": "Comic Sans" }""")]
    [InlineData("""{ "logo": "../secret.png" }""")]
    [InlineData("""{ "socialLinks": ["javascript:evil()"] }""")]
    [InlineData("""{ "landing": { "picture": "../secret.png" } }""")]
    [InlineData("""{ "landing": { "buttons": [{ "text": "Evil", "link": "javascript:evil()" }] } }""")]
    [InlineData("""{ "landing": { "cards": [{ "text": "Evil", "link": "javascript:evil()" }] } }""")]
    public async Task A_look_that_would_break_the_site_is_refused(string look)
    {
        var space = await app.AddSpace();
        var settings = JsonNode.Parse(look)!.AsObject();
        settings["title"] = "Docs";
        var request = new { folder = "", slug = "wrong", target = "", isPublic = false, settings };
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/sites", request));
    }

    private static object CreateRequest(string slug, string target, bool isPublic = true)
    {
        return new { folder = "", slug, target, isPublic, settings = new { title = "Our docs" } };
    }
}
