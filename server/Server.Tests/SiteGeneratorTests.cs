using System.Text.Json;
using System.Text.RegularExpressions;

namespace Server.Tests;

public sealed class SiteGeneratorTestApp : TestApp
{
    public SiteGeneratorTestApp(PostgresFixture postgres) : base(postgres)
    {
        ExtraSettings["Generators:1:Name"] = "Tiny";
        ExtraSettings["Generators:1:Folder"] = Path.Combine(FindRepositoryFolder(), "server/Server.Tests/TinyGenerator");
    }
}

public sealed class SiteGeneratorTests(SiteGeneratorTestApp app) : IClassFixture<SiteGeneratorTestApp>
{
    private static readonly object Settings = new
    {
        title = "Docs",
        nav = new[] { new { folder = "Guides" } },
        landing = new { title = "Welcome <b>", cards = new[] { new { folder = "Guides" } } },
    };

    [Fact]
    public async Task A_generator_can_be_tiny()
    {
        var space = await AddSpaceWithPages();
        var site = await PublishSite(space, "Tiny");

        Assert.Equal("wrote 5 pages", site.GetText("log"));
        await AssertHasAllPages(space);
        Assert.Contains($"<nav><a href=\"/sites/{space}/guides/first\">All guides</a></nav>", await GetPage(space, ""));
    }

    [Fact]
    public async Task A_site_can_change_its_generator()
    {
        var space = await AddSpaceWithPages();
        var overview = await app.Admin.Get($"/api/spaces/{space}/sites");
        var generators = overview.GetProperty("generators").EnumerateArray().Select(name => name.GetString());
        Assert.Equal(["VitePress", "Tiny"], generators);

        // The first generator is the default.
        var site = await PublishSite(space, generator: "");
        Assert.Contains("VPContent", await GetPage(space, "guides/other"));

        var changes = new { isPublic = true, settings = Settings, generator = "Tiny" };
        await app.Admin.Put($"/api/spaces/{space}/sites/{site.GetText("id")}", changes);
        site = await app.WaitUntilBuilt(space, site.GetText("id"));
        Assert.Equal("Tiny", site.GetText("generator"));
        await AssertHasAllPages(space);
        Assert.DoesNotContain("VPContent", await GetPage(space, "guides/other"));
    }

    [Fact]
    public async Task A_generator_must_be_in_the_settings()
    {
        var space = await app.AddSpace();
        var request = new { folder = "", slug = space, isPublic = true, settings = Settings, generator = "Hugo" };
        using var response = await app.Admin.Send(HttpMethod.Post, $"/api/spaces/{space}/sites", request);

        Assert.Equal(400, (int)response.StatusCode);
        Assert.Contains("Hugo", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("# `<!--@include: ../../../package.json-->`")]
    [InlineData("---\ndescription: <!--@include: ../../../package.json-->\n---\n# Page")]
    public async Task A_page_cannot_read_files_of_the_server(string text)
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "page.md", text);
        await PublishSite(space, "VitePress");

        Assert.DoesNotContain("vitepress-generator", await GetPage(space, "page"));
        Assert.Contains("@include: ../../../package.json", await GetPage(space, "page"));
    }

    /// <summary>VitePress would read the text after an encoded empty line as markdown and as a Vue template.</summary>
    [Fact]
    public async Task A_page_cannot_run_code_in_a_site()
    {
        var space = await app.AddSpace();
        const string text = @"a&#13;&#13;\!\[x\]\(x.png\)\{onerror=alert\(1\)\}&#13;&#13;\{\{ 6 \* 7 \}\}&#13;&#13;b";
        await app.Admin.SaveNote(space, "page.md", text);
        await PublishSite(space, "VitePress");

        var html = await GetPage(space, "page");
        Assert.DoesNotContain("<img", html);
        Assert.Contains("{{ 6 * 7 }}", html);
    }

    [Fact]
    public async Task A_description_cannot_leave_its_place()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "page.md", "---\ndescription: '\"><svg onload=alert(1)></script>'\n---\n# Page </script>");
        await PublishSite(space, "VitePress");

        Assert.DoesNotContain("<svg onload", await GetPage(space, "page"));
    }

    /// <summary>VitePress cuts long HTML out of a page's script, between marks that a page could contain too.</summary>
    [Fact]
    public async Task A_page_cannot_end_the_script_that_it_is_in()
    {
        var space = await app.AddSpace();
        var paragraphs = string.Join("\n\n", Enumerable.Range(0, 30).Select(i => $"Paragraph **{i}** and [link](#x)"));
        await app.Admin.SaveNote(space, "page.md", $"# Page\n\nBeginning\n\n``__VP_STATIC_END__`,1)])])}}globalThis.isOpen=1;//``\n\n{paragraphs}");
        await PublishSite(space, "VitePress");

        var html = await GetPage(space, "page");
        var script = Regex.Match(html, @"/sites/[^""]*/assets/page\.md\.[^""]*\.lean\.js").Value;
        Assert.DoesNotContain("isOpen", await GetPage("", script["/sites/".Length..]));
    }

    private async Task<string> AddSpaceWithPages()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "Guides/index.md", "# All guides");
        await app.Admin.SaveNote(space, "Guides/First.md", "# First\n\n:::tabs\n### A\nin a tab\n:::");
        await app.Admin.SaveNote(space, "Guides/Other.md", "# Other \\<b>\n\n[first](First.md)\n\n## A part");
        await app.Admin.SaveNote(space, "Guides/More/index.md", "# More\n\nA folder with a text");

        return space;
    }

    private async Task<JsonElement> PublishSite(string space, string generator)
    {
        var request = new { folder = "", slug = space, isPublic = true, settings = Settings, generator };
        var addedSite = await app.Admin.Post($"/api/spaces/{space}/sites", request);

        return await app.WaitUntilBuilt(space, addedSite.GetText("id"));
    }

    private async Task<string> GetPage(string site, string path)
    {
        using var response = await app.CreateVisitor().Send(HttpMethod.Get, $"/sites/{site}/{path}".Replace("//", "/"));
        Assert.Equal(200, (int)response.StatusCode);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private async Task AssertHasAllPages(string site)
    {
        Assert.Contains("<h1>Welcome &lt;b&gt;</h1>", await GetPage(site, ""));
        Assert.Contains("in a tab", await GetPage(site, "guides/first"));
        Assert.Contains($"href=\"/sites/{site}/guides/first\"", await GetPage(site, "guides/other"));
        Assert.Contains($"url=/sites/{site}/guides/first", await GetPage(site, "guides/"));
        Assert.Contains("A folder with a text", await GetPage(site, "guides/more/"));
        Assert.Contains("# Other", await GetPage(site, "guides/other.md"));
    }
}
