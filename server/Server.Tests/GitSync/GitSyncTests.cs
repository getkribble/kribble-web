namespace Server.Tests.GitSync;

public sealed class GitSyncTests(GitTestApp app) : IClassFixture<GitTestApp>
{
    private const string TwoParagraphs = "# Page\n\nThe first paragraph.\n\nThe second paragraph.\n";

    [Fact]
    public async Task A_connected_folder_gets_the_pages_and_only_the_pictures_that_they_use()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?>
        {
            ["README.md"] = "# Backend",
            ["docs/setup.md"] = "# Setup\n\n![Plan](img/plan.png)",
            ["docs/img/plan.png"] = "a picture",
            ["docs/img/other.png"] = "nobody shows this",
            ["src/main.ts"] = "code",
            [".github/pull_request_template.md"] = "# Hidden",
        });

        repository.Push("Say more", "README.md", "# Backend\n\nIt runs on Linux.");

        var connected = await app.Connect(repository);

        Assert.Equal(["docs/README.md", "docs/docs/setup.md"], await connected.GetPaths());
        Assert.Equal(["docs/docs/img/plan.png"], (await app.Admin.Get($"/api/spaces/{connected.Space}/files")).GetFromEach("path"));
        Assert.Empty(await connected.GetUncommittedPaths());

        var versions = await app.Admin.Get($"/api/spaces/{connected.Space}/versions/docs/README.md");
        Assert.Equal([TestRepository.Author], versions.GetFromEach("author"));

        // The author of the oldest fetched commit is unknown, because the file could be older.
        versions = await app.Admin.Get($"/api/spaces/{connected.Space}/versions/docs/docs/setup.md");
        Assert.Equal(["Git"], versions.GetFromEach("author"));
    }

    [Fact]
    public async Task Only_one_folder_of_a_repository_can_be_connected()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["README.md"] = "# Top", ["docs/setup.md"] = "# Setup" });

        var connected = await app.Connect(repository, folder: "teams/backend", repositoryFolder: "docs");

        Assert.Equal(["teams/backend/setup.md"], await connected.GetPaths());
    }

    [Theory]
    [InlineData("index.md")]
    [InlineData("README.md")]
    public async Task A_new_folder_with_only_a_title_can_be_connected(string folderPage)
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { [folderPage] = "# Backend\n\nIt runs on Linux.", ["setup.md"] = "# Setup" });
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "docs/index.md", "---\norder: 2\n---\n\n# Docs\n\n");

        await app.Admin.Post($"/api/spaces/{space}/git", new { folder = "docs", address = app.GetAddress(repository), repositoryFolder = "" });
        await app.WaitForSync(space, "main");

        var notes = await app.Admin.Get($"/api/spaces/{space}/notes");
        Assert.Equal([$"docs/{folderPage}", "docs/setup.md"], notes.GetFromEach("path").Order(StringComparer.Ordinal));
        Assert.Equal("# Backend\n\nIt runs on Linux.", await app.Admin.GetNoteText(space, $"docs/{folderPage}"));
        Assert.Equal("# Backend\n\nIt runs on Linux.", repository.Read(folderPage));
    }

    [Theory]
    [InlineData("docs/index.md", "# Docs\n\nSome text.")]
    [InlineData("docs/setup.md", "# Setup")]
    public async Task A_folder_with_pages_cannot_be_connected(string path, string text)
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "README.md", "# Backend");
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, path, text);

        var request = new { folder = "docs", address = app.GetAddress(repository), repositoryFolder = "" };
        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/git", request));

        Assert.Equal(text, await app.Admin.GetNoteText(space, path));
    }

    [Fact]
    public async Task Replaced_pages_go_to_the_trash_and_those_in_git_keep_their_comments()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "docs/setup.md", "# Setup\n\nFrom git.");
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "docs/setup.md", "# Setup");
        await app.Admin.SaveNote(space, "docs/old.md", "# Old");
        await app.Admin.SaveNote(space, "docs2.md", "# Elsewhere");
        await app.Admin.Post($"/api/spaces/{space}/comments?path=docs/setup.md", new { text = "Keep me" });

        await app.Admin.Post($"/api/spaces/{space}/git", new
        {
            folder = "docs", address = app.GetAddress(repository), repositoryFolder = "docs", isReplacingPages = true,
        });
        await app.WaitForSync(space, "main");

        var notes = await app.Admin.Get($"/api/spaces/{space}/notes");
        Assert.Equal(["docs/setup.md", "docs2.md"], notes.GetFromEach("path").Order(StringComparer.Ordinal));
        Assert.Equal("# Setup\n\nFrom git.", await app.Admin.GetNoteText(space, "docs/setup.md"));
        Assert.Equal(["Keep me"], (await app.Admin.Get($"/api/spaces/{space}/comments?path=docs/setup.md")).GetFromEach("text"));
        Assert.Equal(["docs/old.md"], (await app.Admin.Get($"/api/spaces/{space}/trash")).GetFromEach("path"));
    }

    [Fact]
    public async Task Nothing_is_replaced_when_the_repository_does_not_have_the_folder()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "README.md", "# Backend");
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "docs/setup.md", "# Setup");

        var request = new { folder = "docs", address = app.GetAddress(repository), repositoryFolder = "docs", isReplacingPages = true };
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/git", request));

        Assert.Equal("# Setup", await app.Admin.GetNoteText(space, "docs/setup.md"));
        Assert.Empty((await app.Admin.Get($"/api/spaces/{space}/git")).EnumerateArray());
    }

    [Fact]
    public async Task Pages_follow_changes_and_deletions_in_git()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);
        await app.Admin.Post($"/api/spaces/{connected.Space}/comments?path=docs/b.md", new { text = "Keep me" });

        repository.Push("Change A, delete B", new Dictionary<string, string?> { ["a.md"] = "# A\n\nmore", ["b.md"] = null, ["c.md"] = "# C" });
        await connected.Fetch();
        Assert.Equal(["docs/a.md", "docs/c.md"], await connected.GetPaths());
        Assert.Equal("# A\n\nmore", await connected.GetText("docs/a.md"));
        var versions = await app.Admin.Get($"/api/spaces/{connected.Space}/versions/docs/a.md");
        Assert.Equal("Change A, delete B", versions[0].GetText("note"));

        // A page that comes back gets its comments back.
        repository.Push("Bring B back", "b.md", "# B again");
        await connected.Fetch();
        Assert.Equal("# B again", await connected.GetText("docs/b.md"));
        var comments = await app.Admin.Get($"/api/spaces/{connected.Space}/comments?path=docs/b.md");
        Assert.Equal(["Keep me"], comments.GetFromEach("text"));
        Assert.Empty(await connected.GetUncommittedPaths());
    }

    [Fact]
    public async Task A_renamed_page_keeps_its_comments_and_links_from_other_folders_follow()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", TwoParagraphs);
        var connected = await app.Connect(repository);
        await app.Admin.Post($"/api/spaces/{connected.Space}/comments?path=docs/a.md", new { text = "Keep me" });
        await app.Admin.SaveNote(connected.Space, "overview.md", "# Overview\n\n[A](docs/a.md)");

        repository.PushRename("a.md", "guides/b.md", TwoParagraphs.Replace("second", "last"));
        await connected.Fetch();

        Assert.Equal(["docs/guides/b.md", "overview.md"], await connected.GetPaths());
        Assert.Contains("last paragraph", await connected.GetText("docs/guides/b.md"));
        Assert.Contains("(docs/guides/b.md)", await connected.GetText("overview.md"));
        var comments = await app.Admin.Get($"/api/spaces/{connected.Space}/comments?path=docs/guides/b.md");
        Assert.Equal(["Keep me"], comments.GetFromEach("text"));
        Assert.Empty(await connected.GetUncommittedPaths());
    }

    [Fact]
    public async Task Share_links_follow_pages_that_are_renamed_or_deleted_in_git()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = TwoParagraphs, ["b.md"] = "# B" });
        var connected = await app.Connect(repository);
        var links = $"/api/spaces/{connected.Space}/share-links";
        await app.Admin.Post(links, new { path = "docs/a.md" });
        await app.Admin.Post(links, new { path = "docs/b.md" });

        repository.PushRename("a.md", "guides/a.md");
        repository.Push("Delete B", "b.md", null);
        await connected.Fetch();

        Assert.Equal(["docs/guides/a.md"], (await app.Admin.Get(links)).GetFromEach("path"));
    }

    [Fact]
    public async Task Changes_on_both_sides_are_merged()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", TwoParagraphs);
        var connected = await app.Connect(repository);

        await using (await connected.PauseSync())
        {
            await connected.Edit("docs/a.md", TwoParagraphs.Replace("first", "FIRST"));
            repository.Push("Change the second", "a.md", TwoParagraphs.Replace("second", "SECOND"));
            await app.Admin.Post($"{connected.BranchAddress}/fetch", new { });
        }

        await connected.WaitForSync();
        var merged = TwoParagraphs.Replace("first", "FIRST").Replace("second", "SECOND");
        Assert.Equal(merged, await connected.GetText("docs/a.md"));
        Assert.Equal(merged, repository.Read("a.md"));

        var versions = await app.Admin.Get($"/api/spaces/{connected.Space}/versions/docs/a.md");
        Assert.Equal(["Admin", TestRepository.Author, "Admin", "Git"], versions.GetFromEach("author"));
        Assert.Equal(["Admin <admin@example.com> Update Page"], connected.GetCommits()[..1]);
    }

    [Fact]
    public async Task Someone_chooses_when_both_changed_the_same_line()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = TwoParagraphs, ["b.md"] = "# B" });
        var connected = await app.Connect(repository);
        var mine = TwoParagraphs.Replace("first", "my");
        var theirs = TwoParagraphs.Replace("first", "their");
        repository.Push("Same line", "a.md", theirs);
        await connected.Edit("docs/a.md", mine);
        await connected.WaitForSync();

        Assert.Equal(mine, await connected.GetText("docs/a.md"));
        Assert.Equal(theirs, repository.Read("a.md"));
        await connected.Edit("docs/b.md", "# Changed");
        await connected.WaitForSync();
        Assert.Equal("# Changed", repository.Read("b.md"));
        Assert.Equal(["docs/a.md"], await connected.GetUncommittedPaths());

        var conflict = await app.Admin.Get($"{connected.BranchAddress}/conflicts/docs/a.md");
        Assert.Equal((TwoParagraphs, mine, theirs), (conflict.GetText("base"), conflict.GetText("mine"), conflict.GetText("theirs")));

        var resolved = TwoParagraphs.Replace("first", "our");
        var body = new { path = "docs/a.md", text = resolved, baseVersion = conflict.GetNumber("version") };
        await app.Admin.Post($"{connected.BranchAddress}/resolve", body);
        await connected.WaitForSync();
        Assert.Equal(resolved, await connected.GetText("docs/a.md"));
        Assert.Equal(resolved, repository.Read("a.md"));
        Assert.Empty(await connected.GetUncommittedPaths());
    }

    [Fact]
    public async Task A_page_that_someone_changes_stays_when_git_deletes_it()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);

        repository.Push("Delete A", "a.md", null);
        await connected.Edit("docs/a.md", "# A\n\nmine");
        await connected.WaitForSync();

        Assert.Equal("# A\n\nmine", await connected.GetText("docs/a.md"));
        Assert.Equal("# A\n\nmine", repository.Read("a.md"));
    }

    [Fact]
    public async Task A_page_that_someone_deletes_comes_back_when_git_changes_it()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);

        repository.Push("Change A", "a.md", "# A\n\nmore");
        await app.Admin.Delete($"/api/spaces/{connected.Space}/notes/docs/a.md");
        await connected.WaitForSync();

        Assert.Equal("# A\n\nmore", await connected.GetText("docs/a.md"));
        Assert.Equal("# A\n\nmore", repository.Read("a.md"));
    }

    [Fact]
    public async Task The_same_page_can_be_written_here_and_in_git()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);

        await using (await connected.PauseSync())
        {
            await app.Admin.SaveNote(connected.Space, "docs/same.md", "# Same");
            await app.Admin.SaveNote(connected.Space, "docs/new.md", "# Mine");
            repository.Push("Add both", new Dictionary<string, string?> { ["same.md"] = "# Same", ["new.md"] = "# Theirs" });
        }

        await connected.WaitForSync();
        Assert.Equal(["docs/new.md"], await connected.GetUncommittedPaths());
        Assert.Equal("# Mine", await connected.GetText("docs/new.md"));
        Assert.Equal("# Theirs", repository.Read("new.md"));
    }

    [Fact]
    public async Task A_force_push_is_followed()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        repository.Push("More", new Dictionary<string, string?> { ["a.md"] = "# A\n\nmore", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);

        repository.RunHere("reset", "--quiet", "--hard", "HEAD~1");
        repository.Push("Another way", "c.md", "# C", force: true);
        await connected.Fetch();

        Assert.Equal(["docs/a.md", "docs/c.md"], await connected.GetPaths());
        Assert.Equal("# A", await connected.GetText("docs/a.md"));
    }

    [Fact]
    public async Task Files_that_can_not_be_here_are_listed_with_a_reason()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?>
        {
            ["a.md"] = "# A\n\n![Large](large.png)",
            ["large.png"] = "version https://git-lfs.github.com/spec/v1\noid sha256:4d7a\nsize 12345\n",
            ["100%.md"] = "# A name that doesn't work in links",
            ["windows.md"] = "\uFEFF# Windows\r\n\r\ntext\r\n",
        });
        repository.PushBytes("Latin", "latin.md", [0x23, 0x20, 0xE9, 0xE9]);
        AddToTree(repository, "120000", "link.md", "/etc/passwd");
        AddToTree(repository, "100644", "A.md", "# Differs only in case");

        var connected = await app.Connect(repository);

        var branch = await app.WaitForSync(connected.Space, "main");
        Assert.Equal("", branch.GetText("error"));
        var skippedPaths = branch.GetProperty("skippedFiles").GetFromEach("path");
        Assert.Equal(["100%.md", "a.md", "latin.md"], skippedPaths.Order(StringComparer.Ordinal));
        Assert.Equal(["docs/A.md", "docs/windows.md"], await connected.GetPaths());
        Assert.Equal("# Windows\n\ntext\n", await connected.GetText("docs/windows.md"));

        // The line breaks of the file in git are kept.
        await connected.Edit("docs/windows.md", "# Windows\n\nchanged\n");
        await connected.WaitForSync();
        Assert.Equal("\uFEFF# Windows\r\n\r\nchanged\r\n", repository.Read("windows.md"));
    }

    [Fact]
    public async Task Sites_count_the_pages_that_changed_in_git()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?>
        {
            ["a.md"] = "# A\n\n![Plan](plan.png)",
            ["b.md"] = "# B",
            ["c.md"] = "# C",
            ["plan.png"] = "a picture",
        });
        var connected = await app.Connect(repository);
        var sites = $"/api/spaces/{connected.Space}/sites";
        var addedSite = await app.Admin.Post(sites, new { folder = "docs", slug = "from-git", target = "", isPublic = false, settings = new { title = "Docs" } });
        await app.WaitUntilBuilt(connected.Space, addedSite.GetText("id"));

        await connected.Fetch();
        Assert.Equal(0, await CountChanges());

        repository.Push("Change B", "b.md", "# B\n\nNew");
        await connected.Fetch();
        Assert.Equal(1, await CountChanges());

        // Kribble's own commit comes back with the next fetch.
        await connected.Edit("docs/c.md", "# C\n\nNew");
        await connected.WaitForSync();
        await connected.Fetch();
        Assert.Equal(2, await CountChanges());

        // Only the picture changes, but the page looks different.
        repository.Pull();
        repository.Push("Better plan", "plan.png", "a better picture");
        await connected.Fetch();
        Assert.Equal(3, await CountChanges());

        repository.Push("Delete C", "c.md", null);
        await connected.Fetch();
        Assert.Equal(3, await CountChanges());

        await app.Admin.Post($"{sites}/{addedSite.GetText("id")}/build", new { });
        await app.WaitUntilBuilt(connected.Space, addedSite.GetText("id"));
        await connected.Fetch();
        Assert.Equal(0, await CountChanges());

        // The same pages again, after the folder was connected anew.
        await app.Admin.Delete($"/api/spaces/{connected.Space}/git/{connected.ConnectionId}");
        await app.Admin.Post(
            $"/api/spaces/{connected.Space}/git",
            new { folder = "docs", address = app.GetAddress(repository), repositoryFolder = "", isReplacingPages = true });
        await connected.WaitForSync();
        Assert.Equal(2, await CountChanges());

        async Task<int> CountChanges()
        {
            var overview = await app.Admin.Get(sites);

            return overview.GetProperty("sites")[0].GetNumber("unpublishedChanges");
        }
    }

    [Fact]
    public async Task A_picture_whose_name_gets_other_capital_letters_is_followed()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "![Logo](Logo.png)", ["Logo.png"] = "a logo" });
        var connected = await app.Connect(repository);

        repository.PushRename("Logo.png", "logo.png");
        repository.Push("Use it", "a.md", "![Logo](logo.png)");
        var branch = await connected.Fetch();

        Assert.Equal("", branch.GetText("error"));
        Assert.Equal(["docs/logo.png"], (await app.Admin.Get($"/api/spaces/{connected.Space}/files")).GetFromEach("path"));
    }

    [Fact]
    public async Task What_is_too_much_for_a_space_is_left_out()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A\n\n![Film](film.mp4)");
        repository.PushBytes("Film", "film.mp4", new byte[GitTestApp.MaxFileSize + 1]);
        repository.Push("Book", "book.md", new string('a', 8_000_001));
        repository.Push("Quotes in quotes", "nested.md", new string('>', 5000));

        var connected = await app.Connect(repository);

        var branch = await app.WaitForSync(connected.Space, "main");
        Assert.Equal("", branch.GetText("error"));
        Assert.Equal(["book.md", "film.mp4", "nested.md"], branch.GetProperty("skippedFiles").GetFromEach("path").Order(StringComparer.Ordinal));
        Assert.Equal(["docs/a.md"], await connected.GetPaths());
    }

    private static void AddToTree(TestRepository repository, string mode, string path, string content)
    {
        var file = Path.GetTempFileName();
        File.WriteAllText(file, content);
        var blobHash = repository.RunHere("hash-object", "-w", file).Trim();
        repository.RunHere("update-index", "--add", "--cacheinfo", $"{mode},{blobHash},{path}");
        repository.RunHere("commit", "--quiet", "-m", "Add " + path);
        repository.RunHere("push", "--quiet", "origin", "HEAD:refs/heads/main");
        File.Delete(file);
    }

    [Fact]
    public async Task A_fetch_that_fails_says_why_and_leaves_the_pages()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);

        repository.RunAtHost("branch", "-m", "main", "trunk");
        var branch = await connected.Fetch();

        Assert.Contains("no branch main", branch.GetText("error"));
        Assert.Equal(["docs/a.md"], await connected.GetPaths());
    }

    [Fact]
    public async Task A_webhook_starts_a_fetch_when_its_signature_is_right()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var address = app.GetAddress(repository);
        repository.Push("Change", "a.md", "# Changed");
        var commit = repository.RunHere("rev-parse", "HEAD").Trim();

        Assert.Equal(401, (int)await app.SendWebhook(address, "main", secret: "wrong"));

        // This secret is valid, but belongs to another git host.
        Assert.Equal(204, (int)await app.SendWebhook(address, "main", secret: "another secret"));
        var branch = await app.WaitForSync(connected.Space, "main");
        Assert.Equal("", branch.GetProperty("webhookReceivedAt").ToString());
        Assert.Equal("# A", await connected.GetText("docs/a.md"));

        Assert.Equal(204, (int)await app.SendWebhook(address, "main"));
        branch = await app.WaitForSync(connected.Space, "main");
        Assert.NotEqual("", branch.GetProperty("webhookReceivedAt").ToString());
        Assert.Equal("# Changed", await connected.GetText("docs/a.md"));

        // A commit that is already in the clone needs no fetch.
        await using var pause = await connected.PauseSync();
        await app.SendWebhook(address, "main", commit: commit);
        Assert.False(await connected.IsSyncing());
        await app.SendWebhook(address, "main", commit: "another");
        Assert.True(await connected.IsSyncing());
    }
}
