namespace Server.Tests;

public sealed class SearchTestApp : TestApp
{
    public SearchTestApp(PostgresFixture postgres)
        : base(postgres)
    {
        ExtraSettings["SearchLanguages:0"] = "english";
        ExtraSettings["SearchLanguages:1"] = "hungarian";
    }
}

public sealed class SearchTests(SearchTestApp app) : IClassFixture<SearchTestApp>
{
    [Fact]
    public async Task Finds_word_forms_beginnings_and_typos()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "hu.md", "# Küldetések\nA játékosok küldetéseket teljesíthetnek a szerveren.");
        await app.Admin.SaveNote(space, "en.md", "# Installing\nPut the plugins into the server's folder.\n\n:::tabs\n### Kubernetes\nx\n:::");
        await app.Admin.SaveNote(space, "no.md", "Nothing to see.");

        await AssertFinds(space, "küldetés", "hu.md");
        await AssertFinds(space, "kuldetesek", "hu.md");
        await AssertFinds(space, "szerver", "hu.md");
        await AssertFinds(space, "játékos", "hu.md");
        await AssertFinds(space, "install", "en.md");
        await AssertFinds(space, "plugin", "en.md");
        await AssertFinds(space, "kube", "en.md");
        await AssertFinds(space, "folders", "en.md");

        // The snippet of a similar spelling has no marked word, because none matches.
        await AssertFinds(space, "kubernets", "en.md", hasMarkedWord: false);

        await AssertFindsNothing(space, "zebra");
        await AssertFindsNothing(space, "& | ! ( :* '");
    }

    private async Task AssertFinds(string space, string words, string expectedPath, bool hasMarkedWord = true)
    {
        var results = await app.Admin.Get($"/api/search?space={space}&words={words}");
        var paths = results.GetFromEach("path");
        Assert.True(paths.FirstOrDefault() == expectedPath, $"{words} finds [{string.Join(", ", paths)}], not {expectedPath}");

        if (hasMarkedWord)
        {
            Assert.Contains('\u0001', results.GetFromEach("snippet")[0]);
        }
    }

    private async Task AssertFindsNothing(string space, string words)
    {
        var results = await app.Admin.Get($"/api/search?space={space}&words={Uri.EscapeDataString(words)}");
        Assert.Empty(results.EnumerateArray());
    }

    [Fact]
    public async Task A_folder_limits_the_search_to_its_pages()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "Crafting/a.md", "Quokkas");
        await app.Admin.SaveNote(space, "Crafting/recipes/b.md", "Quokkas");
        await app.Admin.SaveNote(space, "Crafting too/c.md", "Quokkas");
        await app.Admin.SaveNote(space, "d.md", "Quokkas");

        // The last one is a typo, which searches similar spellings.
        foreach (var words in new[] { "quokkas", "quokas" })
        {
            var results = await app.Admin.Get($"/api/search?words={words}&space={space}&folder=Crafting");
            Assert.Equal(["Crafting/a.md", "Crafting/recipes/b.md"], results.GetFromEach("path").Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task Finds_only_pages_that_the_user_can_read()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "xylophone");
        await app.Admin.SaveNote(space, "b.md", "xylophone");
        await app.Admin.Delete($"/api/spaces/{space}/notes/b.md");
        var results = await app.Admin.Get("/api/search?words=xylophone");
        Assert.Equal(["a.md"], results.GetFromEach("path"));

        var otherUser = await app.AddUser();
        var otherResults = await otherUser.Get("/api/search?words=xylophone");
        Assert.Empty(otherResults.EnumerateArray());
        Assert.Equal(404, await otherUser.GetStatus(HttpMethod.Get, $"/api/search?words=xylophone&space={space}"));
    }
}
