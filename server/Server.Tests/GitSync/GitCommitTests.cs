namespace Server.Tests.GitSync;

public sealed class GitCommitTests(GitTestApp app) : IClassFixture<GitTestApp>
{
    [Fact]
    public async Task Every_save_is_a_commit_of_the_person_who_saved()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B", ["main.ts"] = "code" });
        var connected = await app.Connect(repository);
        var colleague = await app.AddUser();
        await app.SetMember(connected.Space, colleague, "writer");

        await using (await connected.PauseSync())
        {
            await connected.Edit("docs/a.md", "# A\n\nmine");
            await connected.Edit("docs/a.md", "# A\n\nmine and theirs", colleague);
            Assert.Equal(["docs/a.md"], await connected.GetUncommittedPaths());
        }

        await connected.WaitForSync();
        await app.Admin.SaveNote(connected.Space, "docs/new/c.md", "# C");
        await connected.WaitForSync();
        await app.Admin.Delete($"/api/spaces/{connected.Space}/notes/docs/b.md");
        await connected.WaitForSync();

        Assert.Equal(
            [
                "Admin <admin@example.com> Delete B",
                "Admin <admin@example.com> Add C",
                $"{colleague.Name} <{colleague.Email}> Update A",
                "Admin <admin@example.com> Update A",
                "Dora Developer <dora@example.com> Start",
            ],
            connected.GetCommits());
        Assert.Equal("# A\n\nmine", repository.Read("a.md", "main~3"));
        Assert.Equal("# A\n\nmine and theirs", repository.Read("a.md"));
        Assert.Equal(["a.md", "main.ts", "new/c.md"], repository.GetPaths());
        Assert.Empty(await connected.GetUncommittedPaths());

        await connected.Fetch();
        Assert.Equal(["docs/a.md", "docs/new/c.md"], await connected.GetPaths());
        Assert.Equal(5, connected.GetCommits().Length);
    }

    [Fact]
    public async Task What_happens_at_once_is_one_commit()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?>
        {
            ["old/a.md"] = "# A\n\n![Plan](plan.png)",
            ["old/b.md"] = "# B",
            ["old/plan.png"] = "a picture",
            ["index.md"] = "# Start\n\n[A](old/a.md)",
        });
        var connected = await app.Connect(repository);

        await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from = "docs/old", to = "docs/new" });
        await connected.WaitForSync();

        Assert.Equal(["index.md", "new/a.md", "new/b.md", "new/plan.png"], repository.GetPaths());
        Assert.Equal("# Start\n\n[A](new/a.md)", repository.Read("index.md"));

        await using (await connected.PauseSync())
        {
            await app.Admin.SaveNote(connected.Space, "docs/c.md", "# C");
            await app.Admin.SaveNote(connected.Space, "docs/d.md", "# D");
            await app.Admin.SaveNote(connected.Space, "docs/d.md", "# D\n\nmore", baseVersion: 1);
        }

        await connected.WaitForSync();
        Assert.Equal("# D\n\nmore", repository.Read("d.md"));
        Assert.Equal(["Add 2 pages", "Move 2 pages", "Start"], connected.GetCommitMessages());
    }

    [Fact]
    public async Task A_pasted_picture_is_committed_with_its_page()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);

        using var upload = await app.Admin.Send(HttpMethod.Post, $"/api/spaces/{connected.Space}/files/docs/_assets/pasted.png", "pasted"u8.ToArray());
        await connected.Edit("docs/a.md", "# A\n\n![Pasted](_assets/pasted.png)");
        await connected.WaitForSync();

        Assert.Equal("pasted", repository.Read("_assets/pasted.png"));
        Assert.Equal(["Update A", "Start"], connected.GetCommitMessages());
    }

    [Fact]
    public async Task A_commit_names_the_access_token_that_saved()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var token = await app.Admin.Post("/api/tokens", new { name = "agent", canWrite = true });

        await connected.Edit("docs/a.md", "# Changed", app.CreateTokenUser(token.GetText("token")));
        await connected.WaitForSync();

        Assert.Equal(
            "Admin: Update Changed\n\nSaved with the access token \"agent\".\n", repository.RunAtHost("log", "-1", "--format=%an: %B", "main"));
    }

    [Fact]
    public async Task A_repository_can_have_commit_messages_of_its_own()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var address = $"/api/spaces/{connected.Space}/git/{connected.ConnectionId}";
        const string commitMessage = "docs: {{change}}\r\n\r\nBranch: {{Branch}}\r\nSaved-by: {{ Author }}";
        await app.Admin.Send(HttpMethod.Put, address, new { isMainReadOnly = false, commitMessage });

        // Placeholders in a title are not replaced.
        await connected.Edit("docs/a.md", "# The {{Author}} field");
        await connected.WaitForSync();

        Assert.Equal(
            "docs: update The {{Author}} field\n\nBranch: main\nSaved-by: Admin\n", repository.RunAtHost("log", "-1", "--format=%B", "main"));
    }

    [Theory]
    [InlineData("docs")] // all commits would have the same message
    [InlineData("{{Change}} by {{Name}}")]
    [InlineData("{{CHANGE}}")]
    public async Task A_commit_message_that_can_not_work_is_refused(string commitMessage)
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var address = $"/api/spaces/{connected.Space}/git/{connected.ConnectionId}";

        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Put, address, new { isMainReadOnly = false, commitMessage }));
    }

    [Fact]
    public async Task A_commit_follows_what_others_pushed_meanwhile()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A\n\none\n\ntwo\n", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);
        repository.Push("Meanwhile", new Dictionary<string, string?> { ["a.md"] = "# A\n\none\n\nTWO\n", ["b.md"] = "# B\n\nmore" });

        await connected.Edit("docs/a.md", "# A\n\nONE\n\ntwo\n");
        await connected.WaitForSync();

        Assert.Equal("# A\n\nONE\n\nTWO\n", repository.Read("a.md"));
        Assert.Equal(["Admin <admin@example.com> Update A", "Dora Developer <dora@example.com> Meanwhile"], connected.GetCommits()[..2]);
        Assert.Equal("# B\n\nmore", await connected.GetText("docs/b.md"));
        Assert.Empty(await connected.GetUncommittedPaths());
    }

    [Fact]
    public async Task A_page_waits_when_the_git_host_refuses_it()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        var hook = Path.Combine(repository.HostFolder, "hooks/pre-receive");
        await File.WriteAllTextAsync(hook, "#!/bin/sh\necho 'main is protected'\nexit 1\n", TestContext.Current.CancellationToken);

        await connected.Edit("docs/a.md", "# Changed");
        var branch = await connected.WaitForSync();

        Assert.Contains("main is protected", branch.GetText("error"));
        Assert.Equal(["docs/a.md"], await connected.GetUncommittedPaths());
        Assert.Equal("# Changed", await connected.GetText("docs/a.md"));

        // The commit is retried without another save.
        File.Delete(hook);
        branch = await connected.Fetch();
        Assert.Equal("", branch.GetText("error"));
        Assert.Equal("# Changed", repository.Read("a.md"));
    }

    [Fact]
    public async Task On_a_read_only_branch_nobody_can_change_a_page()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A\n\n[Over](../overview.md)", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);
        await app.Admin.SaveNote(connected.Space, "overview.md", "# Overview");
        var notes = $"/api/spaces/{connected.Space}/notes";
        await app.Admin.Send(HttpMethod.Put, $"/api/spaces/{connected.Space}/git/{connected.ConnectionId}", new { isMainReadOnly = true });

        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Put, $"{notes}/docs/a.md", new { text = "x", baseVersion = 1 }));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Put, $"{notes}/docs/new.md", new { text = "x", baseVersion = 0 }));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Delete, $"{notes}/docs/a.md"));
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put })
        {
            Assert.Equal(400, await app.Admin.GetStatus(method, $"/api/spaces/{connected.Space}/files/docs/plan.png", new { }));
        }

        await app.Admin.SaveNote(connected.Space, "more/new.md", "# New");
        (string, string)[] refusedMoves =
            [("docs/a.md", "docs/c.md"), ("docs/a.md", "a.md"), ("overview.md", "docs/overview.md"), ("more", "docs"), ("more", "docs/more")];
        foreach (var (from, to) in refusedMoves)
        {
            Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{connected.Space}/move", new { from, to }));
        }

        // Other pages can move. Links to them in the read-only folder are not updated.
        await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from = "overview.md", to = "start.md" });
        await connected.WaitForSync();
        Assert.Equal(["Start"], connected.GetCommitMessages());

        await app.Admin.Post($"/api/spaces/{connected.Space}/git/{connected.ConnectionId}/branches", new { name = "proposal", isNew = true });
        var branch = await app.WaitForSync(connected.Space, "proposal");
        await app.Admin.SaveNote(branch.GetText("space"), "docs/b.md", "# Better", baseVersion: 1);
        await app.WaitForSync(branch.GetText("space"), "proposal");
        Assert.Equal("# Better", repository.Read("b.md", "proposal"));
        Assert.Equal("# B", repository.Read("b.md"));
    }

    [Fact]
    public async Task A_read_only_folder_can_not_move_to_other_pages()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A\n\n[Over](../../overview.md)");
        var connected = await app.Connect(repository, folder: "old/docs");
        await app.Admin.SaveNote(connected.Space, "overview.md", "# Overview");
        await app.Admin.SaveNote(connected.Space, "new/docs/b.md", "# B");
        await app.Admin.Send(HttpMethod.Put, $"/api/spaces/{connected.Space}/git/{connected.ConnectionId}", new { isMainReadOnly = true });
        var move = $"/api/spaces/{connected.Space}/move";

        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, move, new { from = "old", to = "new" }));

        await app.Admin.Post(move, new { from = "old", to = "deeper/down" });
        var branch = await connected.WaitForSync();
        Assert.Equal("", branch.GetText("error"));
        Assert.Equal(["Start"], connected.GetCommitMessages());
        Assert.Equal("# A\n\n[Over](../../overview.md)", await connected.GetText("deeper/down/docs/a.md"));
    }

    [Fact]
    public async Task A_page_that_is_unreadable_in_git_is_not_replaced_there()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A\n\nbeginning\n\nend");
        var connected = await app.Connect(repository);
        var unreadable = new string('>', 5000);
        repository.Push("Quotes in quotes", "a.md", unreadable);

        await connected.Fetch();
        Assert.Equal("# A\n\nbeginning\n\nend", await connected.GetText("docs/a.md"));

        await connected.Edit("docs/a.md", "# Changed\n\nbeginning\n\nend");
        var branch = await connected.WaitForSync();
        Assert.Contains("can't be read", branch.GetText("error"));
        Assert.Equal(unreadable, repository.Read("a.md"));

        repository.Push("Better", "a.md", "# A\n\nbeginning\n\nmore");
        await connected.Fetch();
        await connected.WaitForSync();
        Assert.Equal("# Changed\n\nbeginning\n\nmore", await connected.GetText("docs/a.md"));
    }

    [Fact]
    public async Task A_branch_with_waiting_pages_can_not_become_read_only()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        var connected = await app.Connect(repository);
        await using var pause = await connected.PauseSync();
        await connected.Edit("docs/a.md", "# Changed");
        var address = $"/api/spaces/{connected.Space}/git/{connected.ConnectionId}";

        Assert.Equal(409, await app.Admin.GetStatus(HttpMethod.Put, address, new { isMainReadOnly = true }));

        // A page that has its old text again needs no commit.
        await connected.Edit("docs/a.md", "# A");
        Assert.Equal(204, await app.Admin.GetStatus(HttpMethod.Put, address, new { isMainReadOnly = true }));
    }

    [Fact]
    public async Task Ordinary_pages_can_move_into_a_repository_and_out_of_it()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);
        await app.Admin.SaveNote(connected.Space, "written-here.md", "# Secret draft");
        await connected.Edit("written-here.md", "# Written here");

        await using (await connected.PauseSync())
        {
            await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from = "written-here.md", to = "docs/written-here.md" });
            await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from = "docs/a.md", to = "a.md" });
            await connected.Edit("a.md", "# Private now");
        }

        await connected.WaitForSync();

        Assert.Equal(["b.md", "written-here.md"], repository.GetPaths());
        Assert.Equal(["a.md", "docs/b.md", "docs/written-here.md"], await connected.GetPaths());

        // Git only gets the versions from the time when the page was in the folder.
        var history = repository.RunAtHost("log", "--patch", "main");
        Assert.DoesNotContain("Secret draft", history);
        Assert.DoesNotContain("Private now", history);
    }

    [Fact]
    public async Task A_page_does_not_replace_a_file_that_is_not_here_and_the_others_do_not_wait_for_it()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", "a.md", "# A");
        repository.PushBytes("Latin", "latin.md", [0x23, 0x20, 0xE9, 0xE9]);
        var connected = await app.Connect(repository);

        await app.Admin.SaveNote(connected.Space, "docs/latin.md", "# Mine");
        await connected.Edit("docs/a.md", "# Changed");
        var branch = await connected.WaitForSync();

        Assert.Contains("another file called latin.md", branch.GetText("error"));
        Assert.Equal(["docs/latin.md"], await connected.GetUncommittedPaths());
        Assert.Equal("# Changed", repository.Read("a.md"));

        await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from = "docs/latin.md", to = "docs/mine.md" });
        branch = await connected.WaitForSync();
        Assert.Equal("", branch.GetText("error"));
        Assert.Equal("# Mine", repository.Read("mine.md"));
    }

    [Fact]
    public async Task Two_pages_can_change_places()
    {
        var repository = app.CreateRepository();
        repository.Push("Start", new Dictionary<string, string?> { ["a.md"] = "# A", ["b.md"] = "# B" });
        var connected = await app.Connect(repository);

        await using (await connected.PauseSync())
        {
            foreach (var (from, to) in new[] { ("docs/a.md", "docs/c.md"), ("docs/b.md", "docs/a.md"), ("docs/c.md", "docs/b.md") })
            {
                await app.Admin.Post($"/api/spaces/{connected.Space}/move", new { from, to });
            }
        }

        await connected.WaitForSync();
        Assert.Equal(("# B", "# A"), (repository.Read("a.md"), repository.Read("b.md")));
        Assert.Equal(["a.md", "b.md"], repository.GetPaths());
        await connected.Fetch();
        Assert.Equal(("# B", "# A"), (await connected.GetText("docs/a.md"), await connected.GetText("docs/b.md")));
    }
}
