using System.Text.Json;

namespace Server.Tests;

public sealed class NoteTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task A_saved_text_is_returned_unchanged()
    {
        const string path = "mappa/árvíz lap.md";
        const string text = "---\nicon: 😀\norder: 2\n---\r\n# Árvíztűrő\n\n:::tabs\n";

        var space = await app.AddSpace();
        var saved = await app.Admin.SaveNote(space, path, text);
        Assert.Equal(1, saved.GetNumber("version"));
        Assert.Equal("Árvíztűrő", saved.GetText("title"));
        Assert.Equal(text, await app.Admin.GetNoteText(space, path));

        // The tabs are never closed.
        Assert.Equal(7, saved.GetProperty("problems")[0].GetNumber("line"));

        var notes = await app.Admin.Get($"/api/spaces/{space}/notes");
        Assert.Equal(path, notes[0].GetText("path"));
        Assert.Equal("Árvíztűrő", notes[0].GetText("title"));
        Assert.Equal(2, notes[0].GetNumber("order"));
    }

    [Theory]
    [InlineData("# Guides", true)]
    [InlineData("---\r\norder: 1\r\n---\r\n\r\n# Guides\r\n", true)]
    [InlineData("---\norder: 1\n---\n", true)]
    [InlineData("# Guides\n\n![](a.png)", false)]
    [InlineData("Guides", false)]
    [InlineData("---\norder: 1\n---\n\ntext\n\n---\n\n# Guides", false)]
    public async Task The_list_says_which_pages_have_only_a_title(string text, bool hasOnlyTitle)
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "guides/index.md", text);

        var notes = await app.Admin.Get($"/api/spaces/{space}/notes");
        Assert.Equal(hasOnlyTitle, notes[0].GetProperty("hasOnlyTitle").GetBoolean());
    }

    [Fact]
    public async Task A_save_needs_the_current_version()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "one");
        await app.Admin.SaveNote(space, "a.md", "two", baseVersion: 1);
        foreach (var wrongVersion in new[] { 0, 1, 3 })
        {
            var request = new { text = "x", baseVersion = wrongVersion };
            Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Put, $"/api/spaces/{space}/notes/a.md", request));
        }

        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Put, $"/api/spaces/{space}/notes/gone.md", new { text = "x", baseVersion = 1 }));
        Assert.Equal("two", await app.Admin.GetNoteText(space, "a.md"));
    }

    [Fact]
    public async Task Only_one_of_many_saves_at_the_same_time_succeeds()
    {
        const int saveCount = 12;

        var space = await app.AddSpace();
        for (var version = 0; version < 3; version++)
        {
            var saves = new List<Task<int>>();
            for (var number = 0; number < saveCount; number++)
            {
                var request = new { text = $"{version} {number}", baseVersion = version };
                saves.Add(app.Admin.GetStatus(HttpMethod.Put, $"/api/spaces/{space}/notes/a.md", request));
            }

            var statuses = await Task.WhenAll(saves);
            Assert.Equal(1, statuses.Count(status => status == 200));
            Assert.Equal(saveCount - 1, statuses.Count(status => status == 409));
        }
    }

    [Theory]
    [InlineData("a.txt")]
    [InlineData("../a.md")]
    [InlineData("a//b.md")]
    [InlineData(".hidden/a.md")]
    [InlineData("a:b.md")]
    [InlineData("con.md")]
    [InlineData("_assets/a.md")]
    [InlineData("a\\b.md")]
    [InlineData(".md")]
    [InlineData("a /b.md")]
    [InlineData("100%.md")]
    [InlineData("a/#1.md")]
    public async Task A_path_that_does_not_work_as_a_file_is_refused(string path)
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "good.md", "x");
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/move", new { from = "good.md", to = path }));
    }

    [Fact]
    public async Task Moving_a_page_updates_the_links_to_and_from_it()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "index.md", "[q](guides/quests.md#start) and [w](https://example.com)");
        await app.Admin.SaveNote(space, "guides/quests.md", "[home](../index.md) ![p](_assets/p.png)");
        await app.Admin.SaveNote(space, "other.md", "no links");

        await app.Admin.Post($"/api/spaces/{space}/move", new { from = "guides/quests.md", to = "play/All quests.md" });
        Assert.Equal("[q](<play/All quests.md#start>) and [w](https://example.com)", await app.Admin.GetNoteText(space, "index.md"));
        Assert.Equal("[home](../index.md) ![p](../guides/_assets/p.png)", await app.Admin.GetNoteText(space, "play/All quests.md"));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/notes/guides/quests.md"));

        var versions = await app.Admin.Get($"/api/spaces/{space}/versions/play/All quests.md");
        Assert.Equal(["Moved from guides/quests.md", ""], versions.GetFromEach("note"));
        var pageWithoutLinks = await app.Admin.Get($"/api/spaces/{space}/notes/other.md");
        Assert.Equal(1, pageWithoutLinks.GetNumber("version"));
    }

    [Fact]
    public async Task Moving_a_folder_moves_its_pages_and_files()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a/one.md", "[two](b/two.md) ![p](_assets/p.png)");
        await app.Admin.SaveNote(space, "a/b/two.md", "[one](../one.md) [out](../../out.md)");
        await app.Admin.SaveNote(space, "out.md", "[one](a/one.md)");
        await app.Admin.SaveNote(space, "ab.md", "not in the folder");
        await app.Admin.Post($"/api/spaces/{space}/files/a/_assets/p.png", new byte[] { 1 });

        await app.Admin.Post($"/api/spaces/{space}/move", new { from = "a", to = "x/y" });
        var notes = await app.Admin.Get($"/api/spaces/{space}/notes");
        Assert.Equal(["ab.md", "out.md", "x/y/b/two.md", "x/y/one.md"], notes.GetFromEach("path"));
        var files = await app.Admin.Get($"/api/spaces/{space}/files");
        Assert.Equal(["x/y/_assets/p.png"], files.GetFromEach("path"));

        Assert.Equal("[two](b/two.md) ![p](_assets/p.png)", await app.Admin.GetNoteText(space, "x/y/one.md"));
        Assert.Equal("[one](../one.md) [out](../../../out.md)", await app.Admin.GetNoteText(space, "x/y/b/two.md"));
        Assert.Equal("[one](x/y/one.md)", await app.Admin.GetNoteText(space, "out.md"));
    }

    [Fact]
    public async Task A_move_never_replaces_a_page()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "a");
        await app.Admin.SaveNote(space, "b.md", "[a](a.md)");
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/move", new { from = "a.md", to = "B.md" }));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/move", new { from = "a.md", to = "b.txt" }));

        Assert.Equal("[a](a.md)", await app.Admin.GetNoteText(space, "b.md"));
    }

    [Fact]
    public async Task The_history_has_every_save_and_its_author()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "1");
        await app.Admin.SaveNote(space, "a.md", "2", baseVersion: 1);
        var versions = await app.Admin.Get($"/api/spaces/{space}/versions/a.md");
        Assert.Equal(["2", "1"], versions.GetFromEach("version"));
        var firstVersion = await app.Admin.Get($"/api/spaces/{space}/version/1/a.md");
        Assert.Equal("1", firstVersion.GetText("text"));

        var user = await app.AddUser();
        await app.SetMember(space, user, "writer");
        await user.SaveNote(space, "a.md", "3", baseVersion: 2);
        versions = await app.Admin.Get($"/api/spaces/{space}/versions/a.md");
        Assert.Equal(["3", "2", "1"], versions.GetFromEach("version"));
        Assert.Equal([user.Name, "Admin", "Admin"], versions.GetFromEach("author"));
    }

    [Fact]
    public async Task Deleted_pages_can_be_restored_from_the_trash()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a/one.md", "1");
        await app.Admin.SaveNote(space, "a/two.md", "2");
        await app.Admin.Delete($"/api/spaces/{space}/notes/a");
        var notes = await app.Admin.Get($"/api/spaces/{space}/notes");
        Assert.Empty(notes.EnumerateArray());

        var trash = await app.Admin.Get($"/api/spaces/{space}/trash");
        Assert.Equal(["a/one.md", "a/two.md"], trash.GetFromEach("path").Order());
        await app.Admin.Post($"/api/spaces/{space}/trash/{FindId(trash, "a/one.md")}/restore", new { });
        Assert.Equal("1", await app.Admin.GetNoteText(space, "a/one.md"));

        await app.Admin.SaveNote(space, "a/two.md", "another");
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/trash/{FindId(trash, "a/two.md")}/restore", new { }));
    }

    private static string FindId(JsonElement notes, string path)
    {
        return notes.EnumerateArray().First(note => note.GetText("path") == path).GetText("id");
    }

    [Fact]
    public async Task Saves_during_a_move_lose_no_text_and_no_link()
    {
        const int pageCount = 6;

        // Each page in f links to one in g, and back.
        var space = await app.AddSpace();
        for (var i = 0; i < pageCount; i++)
        {
            await app.Admin.SaveNote(space, $"f/{i}.md", $"[next](../g/{i}.md)");
            await app.Admin.SaveNote(space, $"g/{i}.md", $"[back](../f/{i}.md)");
        }

        // Save all pages in g while f moves to h.
        var saves = new List<Task<int>>();
        for (var i = 0; i < pageCount; i++)
        {
            var request = new { text = $"changed [back](../f/{i}.md)", baseVersion = 1 };
            saves.Add(app.Admin.GetStatus(HttpMethod.Put, $"/api/spaces/{space}/notes/g/{i}.md", request));
        }

        var move = app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/move", new { from = "f", to = "h" });
        var saveStatuses = await Task.WhenAll(saves);
        Assert.Equal(204, await move);
        Assert.DoesNotContain(500, saveStatuses);

        // Saves before the move got their links updated, and saves after it were refused as outdated.
        for (var i = 0; i < pageCount; i++)
        {
            var text = await app.Admin.GetNoteText(space, $"g/{i}.md");
            var wasSaved = saveStatuses[i] == 200;
            var expectedText = wasSaved ? $"changed [back](../h/{i}.md)" : $"[back](../h/{i}.md)";
            Assert.Equal(expectedText, text);
        }
    }
}
