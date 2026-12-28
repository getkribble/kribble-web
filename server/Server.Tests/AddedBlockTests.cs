using System.IO.Compression;

namespace Server.Tests;

/// <summary>Uses the example block of the blocks repository, which is a folder with plain JavaScript.</summary>
public sealed class AddedBlockTests(AddedBlockTests.AppWithBlocks app) : IClassFixture<AddedBlockTests.AppWithBlocks>
{
    private const string PageWithTimeline = "# News\n\n:::timeline\n### March\nThe first customers.\n\n### June\nMore of them.\n:::\n";

    public sealed class AppWithBlocks : TestApp
    {
        public AppWithBlocks(PostgresFixture postgres)
            : base(postgres)
        {
            ExtraSettings["BlocksFolder"] = Path.Combine(FindRepositoryFolder(), "../kribble-blocks/examples");
        }
    }

    [Fact]
    public async Task Browsers_learn_where_its_files_are_and_get_them()
    {
        var visitor = app.CreateVisitor();

        var block = (await visitor.Get("/api/me")).GetProperty("blocks").EnumerateArray().Single();

        Assert.Equal("/api/blocks/timeline/block.js", block.GetText("definition"));
        foreach (var file in new[] { "definition", "styles", "behaviour" })
        {
            Assert.Equal(200, await visitor.GetStatus(HttpMethod.Get, block.GetText(file)));
        }

        // The command line program installs all files, not only those that browsers need.
        var files = (await visitor.Get("/api/blocks")).EnumerateArray().Select(file => file.GetString());
        Assert.Equal(["timeline/behaviour.js", "timeline/block.js", "timeline/styles.css"], files);
    }

    [Fact]
    public async Task Saving_a_page_reports_the_mistakes_that_the_block_finds()
    {
        var space = await app.AddSpace();

        var goodPage = await app.Admin.SaveNote(space, "a.md", PageWithTimeline);
        var badPage = await app.Admin.SaveNote(space, "b.md", "# News\n\n:::timeline\n### March\nx\n:::\n");

        Assert.Empty(goodPage.GetProperty("problems").EnumerateArray());
        Assert.Equal(["A timeline needs at least two dates."], badPage.GetProperty("problems").GetFromEach("message"));
    }

    [Fact]
    public async Task It_is_in_word_documents()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", PageWithTimeline);

        using var response = await app.Admin.Send(HttpMethod.Post, $"/api/spaces/{space}/export/a.md", new { });
        await using var document = await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken);
        using var zip = new ZipArchive(document);
        using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
        var xml = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);

        // Only the block itself writes the dot before a date.
        Assert.Contains("● ", xml);
        Assert.Contains("The first customers.", xml);
    }
}
