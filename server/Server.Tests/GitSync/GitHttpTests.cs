using System.Diagnostics;
using System.Net;
using System.Text;

namespace Server.Tests.GitSync;

/// <summary>A git host over HTTP that requires a token, like GitHub and Gitea. Uses git's http-backend.</summary>
public sealed class HttpGitHost : IDisposable
{
    private readonly HttpListener listener = new();
    private readonly string folder;

    public HttpGitHost(string folder, string token)
    {
        this.folder = folder;
        ExpectedHeader = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("token:" + token));
        using var portFinder = new System.Net.Sockets.TcpListener(IPAddress.Loopback, port: 0);
        portFinder.Start();
        Address = $"http://localhost:{((IPEndPoint)portFinder.LocalEndpoint).Port}";
        portFinder.Stop();
        listener.Prefixes.Add(Address + "/");
        listener.Start();
        _ = Task.Run(ListenAsync);
    }

    public string Address { get; }

    private string ExpectedHeader { get; }

    public List<string> AcceptedRequests { get; } = [];

    private async Task ListenAsync()
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            await RespondAsync(context);
        }
    }

    private async Task RespondAsync(HttpListenerContext context)
    {
        var (request, response) = (context.Request, context.Response);
        if (request.Url!.AbsolutePath.StartsWith("/moved/", StringComparison.Ordinal))
        {
            response.Redirect(Address + request.Url.PathAndQuery["/moved".Length..]);
            response.Close();

            return;
        }

        if (request.Headers["Authorization"] != ExpectedHeader)
        {
            response.StatusCode = 401;
            response.AddHeader("WWW-Authenticate", "Basic realm=\"git\"");
            response.Close();

            return;
        }

        AcceptedRequests.Add(request.Url.AbsolutePath);
        var startInfo = new ProcessStartInfo("git", ["http-backend"]) { RedirectStandardInput = true, RedirectStandardOutput = true };
        startInfo.Environment["GIT_PROJECT_ROOT"] = folder;
        startInfo.Environment["GIT_HTTP_EXPORT_ALL"] = "1";
        startInfo.Environment["REMOTE_USER"] = "token";
        startInfo.Environment["PATH_INFO"] = request.Url.AbsolutePath;
        startInfo.Environment["QUERY_STRING"] = request.Url.Query.TrimStart('?');
        startInfo.Environment["REQUEST_METHOD"] = request.HttpMethod;
        startInfo.Environment["CONTENT_TYPE"] = request.ContentType ?? "";
        startInfo.Environment["HTTP_CONTENT_ENCODING"] = request.Headers["Content-Encoding"] ?? "";
        startInfo.Environment["GIT_PROTOCOL"] = request.Headers["Git-Protocol"] ?? "";
        using var process = Process.Start(startInfo)!;
        await request.InputStream.CopyToAsync(process.StandardInput.BaseStream);
        process.StandardInput.Close();
        var output = new MemoryStream();
        await process.StandardOutput.BaseStream.CopyToAsync(output);

        var bytes = output.ToArray();
        var headerEnd = bytes.AsSpan().IndexOf("\r\n\r\n"u8);
        foreach (var header in Encoding.ASCII.GetString(bytes, 0, headerEnd).Split("\r\n"))
        {
            var (name, value) = (header[..header.IndexOf(':')], header[(header.IndexOf(':') + 1)..].Trim());
            if (name == "Status")
            {
                response.StatusCode = int.Parse(value[..3]);
            }
            else
            {
                response.AddHeader(name, value);
            }
        }

        await response.OutputStream.WriteAsync(bytes.AsMemory(headerEnd + 4));
        response.Close();
    }

    public void Dispose()
    {
        listener.Close();
    }
}

public sealed class GitHttpTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("git-http-").FullName;

    [Fact]
    public async Task The_token_goes_to_the_git_host_and_nowhere_else()
    {
        const string token = "secret-token";
        var repository = new TestRepository(folder, "project");
        repository.Push("Start", "a.md", "# A");
        repository.RunAtHost("config", "http.receivepack", "true");
        using var host = new HttpGitHost(folder, token);
        var address = host.Address + "/project.git";

        var clone = await Server.GitSync.GitClone.OpenAsync(Path.Combine(folder, "clones"), address, token);
        Assert.Equal("main", await clone.GetDefaultBranchAsync());
        var commit = await clone.FetchBranchAsync("main");
        var files = await clone.GetFilesAsync(commit!, repositoryFolder: "");
        var contents = await clone.ReadBlobsAsync(files.Select(file => file.BlobHash));
        Assert.Equal("# A", Encoding.UTF8.GetString(contents[files[0].BlobHash]));

        var change = new Server.GitSync.GitFileChange("b.md", Encoding.UTF8.GetBytes("# B"));
        var newCommit = await clone.CreateCommitAsync(commit!, [change], "Add B", new Server.GitSync.GitIdentity("Anna", "anna@example.com"), DateTime.UtcNow);
        await clone.PushAsync(newCommit, "main");
        Assert.Equal("# B", repository.Read("b.md"));

        // A wrong token fails at once, because git must not prompt for another one.
        var wrongClone = await Server.GitSync.GitClone.OpenAsync(Path.Combine(folder, "clones"), address, "wrong");
        var exception = await Assert.ThrowsAsync<Server.GitSync.GitException>(wrongClone.GetBranchNamesAsync);
        Assert.DoesNotContain("wrong", exception.Message);

        // The token isn't sent to the target of a redirect.
        host.AcceptedRequests.Clear();
        var movedClone = await Server.GitSync.GitClone.OpenAsync(Path.Combine(folder, "clones"), host.Address + "/moved/project.git", token);
        await Assert.ThrowsAsync<Server.GitSync.GitException>(movedClone.GetBranchNamesAsync);
        Assert.Empty(host.AcceptedRequests);

        // The token isn't stored in the clone either.
        foreach (var file in Directory.EnumerateFiles(Path.Combine(folder, "clones"), "config", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain("extraHeader", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
        }
    }

    public void Dispose()
    {
        TestApp.DeleteFolder(folder);
    }
}
