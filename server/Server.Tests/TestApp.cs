using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Server.Shared;

namespace Server.Tests;

/// <summary>The whole server, with its own database and data folder. Tests use it over HTTP.</summary>
public class TestApp(PostgresFixture postgres) : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "correct horse battery";

    /// <summary>The address that requests come from. The default is a public one.</summary>
    public string RemoteAddress { get; set; } = "203.0.113.1";

    private int lastAddress = 1;

    private readonly string dataFolder = Directory.CreateTempSubdirectory("server-tests-").FullName;
    private string connectionString = "";
    private int nameCount;

    /// <summary>Additional settings, for features that are off by default.</summary>
    protected Dictionary<string, string> ExtraSettings { get; } = [];

    /// <summary>The address of the team that every server starts with. The administrator owns it.</summary>
    public const string Team = "team";

    /// <summary>A team without spaces, for users without access to anything.</summary>
    private const string OtherTeam = "other-team";

    public TestUser Admin { get; private set; } = null!;

    public virtual async ValueTask InitializeAsync()
    {
        connectionString = await postgres.CreateDatabase();
        Admin = await Register("Admin", invite: null);
        await Admin.Post("/api/teams", new { name = "Other team", slug = OtherTeam });
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var repositoryFolder = FindRepositoryFolder();
        builder.UseEnvironment("Test");
        builder.UseSetting("Database", connectionString + ";Maximum Pool Size=15");
        builder.UseSetting("Data", dataFolder);
        builder.UseSetting("Logging:LogLevel:Default", "Error");
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Error");
        builder.UseSetting("Engine", Path.Combine(repositoryFolder, "dist/engine/bin/engine.mjs"));
        builder.UseSetting("Generators:0:Name", "VitePress");
        builder.UseSetting("Generators:0:Folder", Path.Combine(repositoryFolder, "generators/vitepress"));
        builder.UseSetting("NodeProgram", Environment.GetEnvironmentVariable("NODE_PROGRAM") ?? "node");
        foreach (var (name, value) in ExtraSettings)
        {
            builder.UseSetting(name, value);
        }

        builder.ConfigureServices(services => services.AddSingleton<IStartupFilter>(new RemoteAddressFilter(this)));
    }

    /// <summary>For tests that sign in often. Each address has its own limit.</summary>
    public void ChangeRemoteAddress()
    {
        lastAddress++;
        RemoteAddress = $"203.0.113.{lastAddress}";
    }

    /// <summary>Test requests have no remote address, and the server would trust them like a proxy.</summary>
    private sealed class RemoteAddressFilter(TestApp testApp) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.Use((httpContext, nextMiddleware) =>
                {
                    httpContext.Connection.RemoteIpAddress = IPAddress.Parse(testApp.RemoteAddress);

                    return nextMiddleware(httpContext);
                });
                next(app);
            };
        }
    }

    public async Task<JsonElement> WaitUntilBuilt(string space, string siteId)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var overview = await Admin.Get($"/api/spaces/{space}/sites");
            var site = overview.GetProperty("sites").EnumerateArray().Single(site => site.GetText("id") == siteId);
            var status = site.GetText("status");
            Assert.True(status != "failed", site.GetText("log"));
            if (status == "ready")
            {
                return site;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The site wasn't built.");
    }

    protected static string FindRepositoryFolder()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "build.mjs")))
        {
            folder = Path.GetDirectoryName(folder)!;
        }

        return folder;
    }

    /// <summary>Adds a user of another team without spaces, and signs in as this user.</summary>
    public Task<TestUser> AddUser()
    {
        return AddTeamMember(OtherTeam);
    }

    public async Task<TestUser> AddTeamMember(string team, bool isOwner = false)
    {
        var response = await Admin.Post($"/api/teams/{team}/invites", new { isOwner });
        var name = "Person " + Interlocked.Increment(ref nameCount);

        return await Register(name, response.GetText("invite"));
    }

    private async Task<TestUser> Register(string name, string? invite)
    {
        var email = $"{name.ToLowerInvariant().Replace(' ', '.')}@example.com";
        var user = new TestUser(CreateClient(), name, email);
        await user.Post("/api/accounts", new { name, email, password = Password, invite });

        return user;
    }

    public TestUser CreateVisitor()
    {
        return new TestUser(CreateClient(), name: "", email: "");
    }

    public TestUser CreateTokenUser(string token)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return new TestUser(client, name: "", email: "");
    }

    /// <summary>Adds a team that the administrator owns, and returns its address.</summary>
    public async Task<string> AddTeam()
    {
        var slug = "team-" + Interlocked.Increment(ref nameCount);
        await Admin.Post("/api/teams", new { name = slug, slug });

        return slug;
    }

    public async Task<string> AddSpace(string team = Team, string teamRole = "writer")
    {
        var slug = "space-" + Interlocked.Increment(ref nameCount);
        await Admin.Post("/api/spaces", new { name = slug, slug, team, teamRole });

        return slug;
    }

    public Task SetMember(string space, TestUser user, string role)
    {
        return Admin.Post($"/api/spaces/{space}/members", new { user.Email, role });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        DeleteFolder(dataFolder);
    }

    public static void DeleteFolder(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            // Git writes read-only files, which Windows doesn't delete.
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(folder, recursive: true);
    }
}
