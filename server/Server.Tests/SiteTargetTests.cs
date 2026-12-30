using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Options;
using Server.Publishing;
using Server.Shared;

namespace Server.Tests;

public sealed class SiteTargetTests : IDisposable
{
    private readonly string workFolder = Directory.CreateTempSubdirectory("targets-").FullName;

    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Directory.Delete(workFolder, recursive: true);
    }

    [Fact]
    public async Task A_folder_target_never_touches_the_files_of_others()
    {
        var rootFolder = Path.Combine(workFolder, "www");
        var target = CreateFolderTarget(rootFolder);
        var site = CreateSite("docs");
        Assert.Equal("https://docs.example.com/", await target.GetAddressAsync(site, CancellationToken));

        var firstBuild = CreateBuild(new() { ["index.html"] = "1", ["old/deep/page.html"] = "x" });
        await target.PublishAsync(site, firstBuild, CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(rootFolder, "docs/theirs.txt"), "keep", CancellationToken);

        var secondBuild = CreateBuild(new() { ["index.html"] = "2", ["new.html"] = "x" });
        await target.PublishAsync(site, secondBuild, CancellationToken);
        Assert.Equal("2", await File.ReadAllTextAsync(Path.Combine(rootFolder, "docs/index.html"), CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(rootFolder, "docs/old")));
        Assert.True(File.Exists(Path.Combine(rootFolder, "docs/theirs.txt")));

        var otherBuild = CreateBuild(new() { ["index.html"] = "3" });
        await Assert.ThrowsAsync<InvalidRequestException>(() => target.PublishAsync(CreateSite("docs"), otherBuild, CancellationToken));
        Directory.CreateDirectory(Path.Combine(rootFolder, "other"));
        await File.WriteAllTextAsync(Path.Combine(rootFolder, "other/index.html"), "theirs", CancellationToken);
        await Assert.ThrowsAsync<InvalidRequestException>(() => target.PublishAsync(CreateSite("other"), otherBuild, CancellationToken));
        Assert.Equal("theirs", await File.ReadAllTextAsync(Path.Combine(rootFolder, "other/index.html"), CancellationToken));

        await target.UnpublishAsync(site, CancellationToken);
        var remainingFiles = Directory.GetFiles(Path.Combine(rootFolder, "docs"), "*", SearchOption.AllDirectories);
        Assert.Equal(["theirs.txt"], remainingFiles.Select(Path.GetFileName));
        await target.UnpublishAsync(CreateSite("never-there"), CancellationToken);
    }

    [Fact]
    public async Task A_changed_manifest_can_not_delete_files_outside_the_folder()
    {
        var rootFolder = Path.Combine(workFolder, "www");
        var target = CreateFolderTarget(rootFolder);
        var site = CreateSite("docs");
        await target.PublishAsync(site, CreateBuild(new() { ["index.html"] = "1" }), CancellationToken);

        var secretFile = Path.Combine(rootFolder, "secret.txt");
        await File.WriteAllTextAsync(secretFile, "keep", CancellationToken);
        var manifest = $$$"""{"site":"{{{site.Id}}}","files":{"../secret.txt":"x"}}""";
        await File.WriteAllTextAsync(Path.Combine(rootFolder, "docs", FolderTarget.ManifestFileName), manifest, CancellationToken);

        await target.UnpublishAsync(site, CancellationToken);
        Assert.True(File.Exists(secretFile));
    }

    [Fact]
    public async Task An_ssh_target_publishes_to_another_server()
    {
        await using var server = await StartSshServer();
        var keyFile = Path.Combine(workFolder, "key");
        await File.WriteAllBytesAsync(keyFile, await server.ReadFileAsync("/key", CancellationToken), CancellationToken);
        var settings = new TargetSettings
        {
            Name = "ssh",
            Kind = TargetKind.Ssh,
            Folder = "/srv/www",
            Address = "https://{site}.example.com/",
            Host = server.Hostname,
            Port = server.GetMappedPublicPort(SshPort),
            User = "deploy",
            KeyFile = keyFile,
            Passphrase = KeyPassphrase,
            HostKey = await RunCommand(server, "cat /etc/ssh/ssh_host_ed25519_key.pub"),
        };
        settings.Validate();
        var target = new FolderTarget(settings);
        var site = CreateSite("docs");

        var firstBuild = CreateBuild(new() { ["index.html"] = "1", ["assets/deep/a.js"] = "x" });
        var secondBuild = CreateBuild(new() { ["index.html"] = "árvíz", ["b/c.html"] = "x" });
        await target.PublishAsync(site, firstBuild, CancellationToken);
        await target.PublishAsync(site, secondBuild, CancellationToken);
        Assert.Equal("árvíz", await RunCommand(server, "cat /srv/www/docs/index.html"));
        Assert.Equal(
            "/srv/www/docs/.published.json\n/srv/www/docs/b/c.html\n/srv/www/docs/index.html",
            await RunCommand(server, "find /srv/www -type f | sort"));
        Assert.Equal("", await RunCommand(server, "find /srv/www -name assets"));

        settings.HostKey = await RunCommand(server, "cat /etc/ssh/ssh_host_rsa_key.pub");
        await target.PublishAsync(site, CreateBuild(new() { ["index.html"] = "2" }), CancellationToken);

        settings.HostKey = await RunCommand(server, "cat /key.pub");
        var thirdBuild = CreateBuild(new() { ["index.html"] = "3" });
        await Assert.ThrowsAsync<InvalidRequestException>(() => target.PublishAsync(site, thirdBuild, CancellationToken));
        Assert.Equal("2", await RunCommand(server, "cat /srv/www/docs/index.html"));

        settings.HostKey = await RunCommand(server, "cat /etc/ssh/ssh_host_ed25519_key.pub");
        await target.UnpublishAsync(site, CancellationToken);
        Assert.Equal("", await RunCommand(server, "find /srv/www -type f"));
    }

    [Fact]
    public async Task A_cloudflare_target_publishes_each_site_as_a_worker()
    {
        await using var cloudflare = await FakeCloudflare.Start();
        var settings = new TargetSettings
        {
            Name = "cf",
            Kind = TargetKind.Cloudflare,
            Account = FakeCloudflare.Account,
            Token = FakeCloudflare.ApiToken,
            Prefix = "docs-",
            Api = cloudflare.Address,
        };
        settings.Validate();
        var target = new CloudflareTarget(settings);
        var site = CreateSite("our-site");
        const string workerName = "docs-our-site";

        var firstBuild = CreateBuild(new() { ["index.html"] = "1", ["a/b.css"] = "same", ["c.css"] = "same" });
        Assert.Equal("https://docs-our-site.our-company.workers.dev/", await target.GetAddressAsync(site, CancellationToken));
        await target.PublishAsync(site, firstBuild, CancellationToken);
        var pages = cloudflare.GetPages(workerName);
        Assert.Equal(["/a/b.css", "/c.css", "/index.html"], pages.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("same", pages["/c.css"]);

        Assert.Equal(2, cloudflare.AssetCount);

        site = site with { Build = 1 };
        await target.PublishAsync(site, firstBuild, CancellationToken);
        Assert.Equal(2, cloudflare.AssetCount);
        await target.PublishAsync(site, CreateBuild(new() { ["index.html"] = "2", ["c.css"] = "same" }), CancellationToken);
        Assert.Equal(3, cloudflare.AssetCount);
        Assert.Equal("2", cloudflare.GetPages(workerName)["/index.html"]);

        // A site that was never published can't replace or delete an existing Worker.
        var otherSite = CreateSite("our-site");
        var otherBuild = CreateBuild(new() { ["index.html"] = "3" });
        await Assert.ThrowsAsync<InvalidRequestException>(() => target.PublishAsync(otherSite, otherBuild, CancellationToken));
        await target.UnpublishAsync(otherSite, CancellationToken);
        Assert.Equal("2", cloudflare.GetPages(workerName)["/index.html"]);

        await target.UnpublishAsync(site, CancellationToken);
        Assert.Empty(cloudflare.WorkerNames);
        await target.UnpublishAsync(site, CancellationToken);

        settings.Token = "wrong";
        var exception = await Assert.ThrowsAnyAsync<Exception>(() => target.PublishAsync(site, firstBuild, CancellationToken));
        Assert.Equal("Cloudflare answered 403: Authentication error (10000)", exception.Message);
    }

    [Theory]
    [InlineData("https://example.com/docs/")] // every site would have the same address
    [InlineData("https://example.com/{site}")]
    [InlineData("docs/{site}/")]
    [InlineData("")]
    public void A_wrong_address_in_the_settings_is_refused(string address)
    {
        var settings = new TargetSettings { Name = "x", Folder = "/srv", Address = address };
        Assert.Throws<InvalidOperationException>(settings.Validate);
    }

    [Theory]
    [InlineData("kribble.example.com")]
    [InlineData("https://example.com/kribble")]
    public void A_wrong_address_of_the_server_is_refused(string address)
    {
        var settings = Options.Create(new Settings { Address = address });
        Assert.Throws<InvalidOperationException>(() => new SiteTargets(new ThisServerTarget(settings), settings));
    }

    private static FolderTarget CreateFolderTarget(string rootFolder)
    {
        return new FolderTarget(new TargetSettings
        {
            Kind = TargetKind.Folder,
            Folder = rootFolder,
            Address = "https://{site}.example.com/",
        });
    }

    private static Site CreateSite(string slug)
    {
        return new Site(
            Id: Guid.NewGuid(),
            SpaceId: Guid.NewGuid(),
            Folder: "",
            Slug: slug,
            Target: "x",
            Generator: SiteGenerators.Default,
            Address: "",
            Settings: new SiteSettings("Docs"),
            IsPublic: true,
            Status: SiteStatus.Building,
            Log: "",
            Build: 0,
            BuiltAt: null,
            PagesReadAt: null);
    }

    /// <summary>Creates a finished build from texts by their paths, and returns its folder.</summary>
    private string CreateBuild(Dictionary<string, string> files)
    {
        var buildFolder = Path.Combine(workFolder, Guid.NewGuid().ToString());
        foreach (var (path, text) in files)
        {
            var file = Path.Combine(buildFolder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        return buildFolder;
    }

    // ---- SSH server ----

    private const int SshPort = 22;
    private const string KeyPassphrase = "only for this test";

    /// <summary>
    /// A server where the user deploy can write to /srv/www. The user signs in with the
    /// key in /key, which has the passphrase <see cref="KeyPassphrase"/>.
    /// </summary>
    private static async Task<IContainer> StartSshServer()
    {
        const string setup =
            $"""
            apk add --no-cache openssh-server openssh-sftp-server openssh-keygen >/dev/null &&
            adduser -D deploy && passwd -u deploy; ssh-keygen -A >/dev/null &&
            ssh-keygen -q -t ed25519 -N '{KeyPassphrase}' -f /key && mkdir -p /home/deploy/.ssh /srv/www &&
            cp /key.pub /home/deploy/.ssh/authorized_keys && chown -R deploy /home/deploy /srv/www && exec /usr/sbin/sshd -D -e
            """;
        var server = new ContainerBuilder("alpine:3.22")
            .WithEntrypoint("sh", "-c", setup.ReplaceLineEndings("\n"))
            .WithPortBinding(SshPort, assignRandomHostPort: true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilMessageIsLogged("Server listening"))
            .Build();
        await server.StartAsync(CancellationToken);

        return server;
    }

    private static async Task<string> RunCommand(IContainer server, string command)
    {
        var result = await server.ExecAsync(["sh", "-c", command], CancellationToken);

        return result.Stdout.Trim();
    }
}
