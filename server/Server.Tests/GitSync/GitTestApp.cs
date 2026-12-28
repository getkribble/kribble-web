using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Server.GitSync;

namespace Server.Tests.GitSync;

public sealed class GitTestApp : TestApp
{
    public const int MaxFileSize = 5 * 1024 * 1024;

    private const string WebhookSecret = "webhook secret";

    private readonly string repositoriesFolder = Directory.CreateTempSubdirectory("git-hosts-").FullName;
    private int repositoryCount;

    public GitTestApp(PostgresFixture postgres) : base(postgres)
    {
        ExtraSettings["Generators:1:Name"] = "Tiny";
        ExtraSettings["Generators:1:Folder"] = Path.Combine(FindRepositoryFolder(), "server/Server.Tests/TinyGenerator");
        ExtraSettings["MaxFileSize"] = MaxFileSize.ToString();
        ExtraSettings["GitHosts:0:Address"] = HostAddress;
        ExtraSettings["GitHosts:0:WebhookSecret"] = WebhookSecret;
        ExtraSettings["GitHosts:0:Teams:0"] = Team;
        ExtraSettings["GitHosts:1:Address"] = "https://git.example.com/other-company";
        ExtraSettings["GitHosts:1:WebhookSecret"] = "another secret";
        ExtraSettings["GitHosts:1:Teams:0"] = "other-team";
    }

    public string HostAddress => new Uri(repositoriesFolder).AbsoluteUri;

    public TestRepository CreateRepository()
    {
        return new TestRepository(repositoriesFolder, "repository-" + Interlocked.Increment(ref repositoryCount));
    }

    public string GetAddress(TestRepository repository)
    {
        return $"{HostAddress}/{repository.Name}";
    }

    /// <summary>
    /// Adds a space with the folder "docs" connected to the repository, and waits for the first fetch.
    /// </summary>
    public async Task<ConnectedSpace> Connect(TestRepository repository, string folder = "docs", string repositoryFolder = "")
    {
        var space = await AddSpace();
        await Admin.Post($"/api/spaces/{space}/git", new { folder, address = GetAddress(repository), repositoryFolder });
        var connection = await WaitForSync(space, "main");

        return new ConnectedSpace(this, repository, space, connection.GetProperty("id").GetGuid(), connection.GetText("branchId"));
    }

    /// <summary>
    /// Waits until there is nothing left to fetch or commit. Returns the branch, with the
    /// id of the connection as "id".
    /// </summary>
    public async Task<JsonElement> WaitForSync(string space, string branchName)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            foreach (var connection in (await Admin.Get($"/api/spaces/{space}/git")).EnumerateArray())
            {
                var branch = connection.GetProperty("branches").EnumerateArray().First(branch => branch.GetText("name") == branchName);
                if (!branch.GetProperty("isSyncing").GetBoolean())
                {
                    return JsonSerializer.SerializeToElement(new
                    {
                        id = connection.GetText("id"),
                        branchId = branch.GetText("id"),
                        space = branch.GetText("space"),
                        error = branch.GetText("error"),
                        skippedFiles = branch.GetProperty("skippedFiles"),
                        webhookReceivedAt = connection.GetProperty("webhookReceivedAt"),
                    });
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The branch wasn't synced.");
    }

    public async Task<HttpStatusCode> SendWebhook(string address, string branch, string secret = WebhookSecret, string? commit = null)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            @ref = "refs/heads/" + branch,
            after = commit,
            repository = new { clone_url = address + ".git" },
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/git/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(signature));
        using var response = await CreateVisitor().Client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteFolder(repositoriesFolder);
    }
}

public sealed record ConnectedSpace(GitTestApp App, TestRepository Repository, string Space, Guid ConnectionId, string BranchId)
{
    public string BranchAddress => $"/api/spaces/{Space}/git/branches/{BranchId}";

    public async Task<JsonElement> Fetch()
    {
        await App.Admin.Post($"{BranchAddress}/fetch", new { });

        return await App.WaitForSync(Space, "main");
    }

    /// <summary>The paths of all pages in the space, in ordinal order.</summary>
    public async Task<string[]> GetPaths()
    {
        var notes = await App.Admin.Get($"/api/spaces/{Space}/notes");

        return notes.GetFromEach("path").Order(StringComparer.Ordinal).ToArray();
    }

    public Task<string> GetText(string path)
    {
        return App.Admin.GetNoteText(Space, path);
    }

    public async Task Edit(string path, string text, TestUser? user = null)
    {
        var note = await (user ?? App.Admin).Get($"/api/spaces/{Space}/notes/{path}");
        await (user ?? App.Admin).SaveNote(Space, path, text, note.GetNumber("version"));
    }

    /// <summary>Waits until all saved pages are committed or refused.</summary>
    public Task<JsonElement> WaitForSync()
    {
        return App.WaitForSync(Space, "main");
    }

    public async Task<bool> IsSyncing()
    {
        return (await App.Admin.Get($"/api/spaces/{Space}/git"))[0].GetProperty("branches")[0].GetProperty("isSyncing").GetBoolean();
    }

    public async Task<string[]> GetUncommittedPaths()
    {
        var connections = await App.Admin.Get($"/api/spaces/{Space}/git");

        return connections[0].GetProperty("branches")[0].GetProperty("uncommittedPaths").EnumerateArray().Select(path => path.GetString()!).ToArray();
    }

    public string[] GetCommits()
    {
        return Repository.RunAtHost("log", "--format=%an <%ae> %s", "main").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    public string[] GetCommitMessages()
    {
        return Repository.RunAtHost("log", "--format=%s", "main").Split('\n', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Blocks fetches and commits until the result is disposed, by holding the lock of the repository.
    /// </summary>
    public async Task<IAsyncDisposable> PauseSync()
    {
        await using var scope = App.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<GitConnectionRepository>();
        while (true)
        {
            var repositoryLock = await repository.TryLockRepositoryAsync(App.GetAddress(Repository));
            if (repositoryLock is not null)
            {
                return repositoryLock;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        }
    }
}
