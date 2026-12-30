using System.Text.Json;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Novell.Directory.Ldap;
using Server.Ldap;

namespace Server.Tests;

public sealed class LdapTestApp(PostgresFixture postgres) : TestApp(postgres)
{
    public const string PeopleDn = "ou=people,dc=example,dc=org";
    public const string GroupsDn = "ou=groups,dc=example,dc=org";
    public const string AdminDn = "cn=admin,dc=example,dc=org";
    public const string AdminPassword = "admin";

    public const string Space = "handbook";

    private const int PlainPort = 389;
    private const int TlsPort = 636;

    private readonly IContainer container = new ContainerBuilder("osixia/openldap:1.5.0")
        .WithEnvironment("LDAP_TLS_VERIFY_CLIENT", "never")
        .WithPortBinding(PlainPort, assignRandomHostPort: true)
        .WithPortBinding(TlsPort, assignRandomHostPort: true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
            "ldapwhoami", "-x", "-H", "ldaps://localhost", "-D", AdminDn, "-w", AdminPassword))
        .Build();

    private readonly LdapConnection connection = new();

    public string PlainUrl => $"ldap://localhost:{container.GetMappedPublicPort(PlainPort)}";
    public string TlsUrl => $"ldaps://localhost:{container.GetMappedPublicPort(TlsPort)}";

    public override async ValueTask InitializeAsync()
    {
        await container.StartAsync();
        await connection.ConnectAsync("localhost", container.GetMappedPublicPort(PlainPort));
        await connection.BindAsync(AdminDn, AdminPassword);
        await AddEntry(PeopleDn, new() { ["objectClass"] = "organizationalUnit" });
        await AddEntry(GroupsDn, new() { ["objectClass"] = "organizationalUnit" });

        ExtraSettings["Directories:0:Name"] = "company";
        ExtraSettings["Directories:0:Url"] = TlsUrl;
        ExtraSettings["Directories:0:AcceptAnyCertificate"] = "true";
        ExtraSettings["Directories:0:BindDn"] = AdminDn;
        ExtraSettings["Directories:0:BindPassword"] = AdminPassword;
        ExtraSettings["Directories:0:UserBaseDn"] = PeopleDn;
        ExtraSettings["Directories:0:GroupBaseDn"] = GroupsDn;
        ExtraSettings["Directories:0:SpaceGroups:0:Group"] = $"cn=writers,{GroupsDn}";
        ExtraSettings["Directories:0:SpaceGroups:0:Space"] = Space;
        ExtraSettings["Directories:0:SpaceGroups:0:Role"] = "Writer";

        // In capitals, because DNs are case-insensitive.
        ExtraSettings["Directories:0:SpaceGroups:1:Group"] = $"CN=readers,{GroupsDn}";
        ExtraSettings["Directories:0:SpaceGroups:1:Space"] = Space;
        ExtraSettings["Directories:0:SpaceGroups:1:Role"] = "Reader";

        ExtraSettings["Directories:0:TeamGroups:0:Group"] = $"cn=developers,{GroupsDn}";
        ExtraSettings["Directories:0:TeamGroups:0:Team"] = Team;
        ExtraSettings["Directories:0:TeamGroups:1:Group"] = $"cn=leads,{GroupsDn}";
        ExtraSettings["Directories:0:TeamGroups:1:Team"] = Team;
        ExtraSettings["Directories:0:TeamGroups:1:IsOwner"] = "true";

        await base.InitializeAsync();
        await Admin.Post("/api/spaces", new { name = "Handbook", slug = Space, team = Team, teamRole = "none" });
    }

    /// <summary>Adds a person with the password <see cref="TestApp.Password"/>.</summary>
    public Task AddPerson(string uid, string name)
    {
        return AddEntry($"uid={uid},{PeopleDn}", new()
        {
            ["objectClass"] = "inetOrgPerson",
            ["cn"] = name,
            ["sn"] = name,
            ["displayName"] = name,
            ["mail"] = uid + "@example.org",
            ["userPassword"] = Password,
        });
    }

    public Task AddGroup(string name, string memberUid)
    {
        return AddEntry($"cn={name},{GroupsDn}", new()
        {
            ["objectClass"] = "groupOfNames",
            ["member"] = $"uid={memberUid},{PeopleDn}",
        });
    }

    private Task AddEntry(string dn, Dictionary<string, string> values)
    {
        var attributes = new LdapAttributeSet();
        foreach (var (name, value) in values)
        {
            attributes.Add(new LdapAttribute(name, value));
        }

        return connection.AddAsync(new LdapEntry(dn, attributes));
    }

    public Task SetEmail(string uid, string email)
    {
        var change = new LdapModification(LdapModification.Replace, new LdapAttribute("mail", email));

        return connection.ModifyAsync($"uid={uid},{PeopleDn}", change);
    }

    /// <summary>Two entries with one login, for example after moving a person between departments.</summary>
    public async Task AddSecondEntry(string uid)
    {
        await AddEntry($"ou=second,{PeopleDn}", new() { ["objectClass"] = "organizationalUnit" });
        await AddEntry($"uid={uid},ou=second,{PeopleDn}", new() { ["objectClass"] = "inetOrgPerson", ["cn"] = uid, ["sn"] = uid });
    }

    public Task DeleteSecondEntry(string uid)
    {
        return connection.DeleteAsync($"uid={uid},ou=second,{PeopleDn}");
    }

    public Task DeletePerson(string uid)
    {
        return connection.DeleteAsync($"uid={uid},{PeopleDn}");
    }

    public Task DeleteGroup(string name)
    {
        return connection.DeleteAsync($"cn={name},{GroupsDn}");
    }

    public async Task<TestUser> SignIn(string login)
    {
        var user = new TestUser(CreateClient(), name: login, email: login);
        await user.Post("/api/session", new { email = login, password = Password });

        return user;
    }

    public async Task SyncAccounts()
    {
        await using var scope = Services.CreateAsyncScope();
        var ldapAccountService = scope.ServiceProvider.GetRequiredService<LdapAccountService>();
        await ldapAccountService.SyncAllAccountsAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        connection.Dispose();
        await container.DisposeAsync();
    }
}

public sealed class LdapTests : IClassFixture<LdapTestApp>
{
    private readonly LdapTestApp app;

    public LdapTests(LdapTestApp app)
    {
        this.app = app;
        app.ChangeRemoteAddress();
    }

    [Fact]
    public async Task People_from_the_directory_sign_in_without_an_invite()
    {
        await app.AddPerson("anna", "Kovács Anna");
        var user = await app.SignIn("anna");
        var account = await GetAccount(user);
        Assert.Equal("Kovács Anna", account.GetText("name"));
        Assert.Equal("anna@example.org", account.GetText("email"));

        var sameUser = await app.SignIn("anna@example.org");
        var sameAccount = await GetAccount(sameUser);
        Assert.Equal(account.GetText("userId"), sameAccount.GetText("userId"));

        // The password belongs to the directory and can't be changed in Kribble.
        var passwords = new { current = TestApp.Password, next = "another password" };
        Assert.Equal(403, await user.GetStatus(HttpMethod.Put, "/api/me/password", passwords));
    }

    [Fact]
    public async Task Wrong_passwords_and_logins_with_filter_characters_are_refused()
    {
        await app.AddPerson("bela", "Béla");
        var visitor = app.CreateVisitor();
        var attempts = new[]
        {
            new { email = "bela", password = "wrong password" },
            new { email = "bela", password = "" },
            new { email = "*", password = TestApp.Password },
            new { email = "bel*", password = TestApp.Password },
            new { email = "x)(uid=bela", password = TestApp.Password },
            new { email = "nobody", password = TestApp.Password },
        };

        foreach (var attempt in attempts)
        {
            var status = await visitor.GetStatus(HttpMethod.Post, "/api/session", attempt);
            Assert.True(status == 401, $"Signing in with {attempt} returned {status}.");
        }
    }

    [Fact]
    public async Task Groups_give_roles_and_take_them_away()
    {
        await app.AddPerson("cili", "Cili");
        await app.AddGroup("writers", "cili");
        await app.AddGroup("readers", "cili");
        var user = await app.SignIn("cili");

        // With two groups, the higher role counts.
        Assert.Equal("writer", await GetRole(user));

        await app.DeleteGroup("writers");
        await app.SyncAccounts();
        Assert.Equal("reader", await GetRole(user));

        await app.DeleteGroup("readers");
        await app.SyncAccounts();
        Assert.Equal(404, await user.GetStatus(HttpMethod.Get, $"/api/spaces/{LdapTestApp.Space}/notes"));

        // A role that was set manually isn't changed by the groups.
        await app.Admin.Post($"/api/spaces/{LdapTestApp.Space}/members", new { email = "cili@example.org", role = "owner" });
        await app.SyncAccounts();
        Assert.Equal("owner", await GetRole(user));
    }

    [Fact]
    public async Task Groups_open_teams_and_close_them_again()
    {
        await app.AddPerson("feri", "Feri");
        await app.AddGroup("developers", "feri");
        await app.AddGroup("leads", "feri");
        var user = await app.SignIn("feri");
        Assert.Equal((true, true), await GetPlaceInTeam(user));

        await app.DeleteGroup("leads");
        await app.SyncAccounts();
        Assert.Equal((true, false), await GetPlaceInTeam(user));

        await app.DeleteGroup("developers");
        await app.SyncAccounts();
        var teams = await user.Get("/api/teams");
        Assert.Equal(0, teams.GetArrayLength());

        // A membership that was set manually isn't changed by the groups.
        await app.Admin.Post($"/api/teams/{TestApp.Team}/members", new { email = "feri@example.org", isOwner = false });
        await app.SyncAccounts();
        Assert.Equal((true, false), await GetPlaceInTeam(user));
    }

    [Fact]
    public async Task Whoever_leaves_the_directory_loses_access_and_can_come_back()
    {
        await app.AddPerson("dani", "Dani");
        var user = await app.SignIn("dani");
        var response = await user.Post("/api/tokens", new { name = "script", canWrite = false });
        var script = app.CreateTokenUser(response.GetText("token"));
        await script.Get("/api/spaces");

        await app.DeletePerson("dani");
        await app.SyncAccounts();
        Assert.Equal(401, await user.GetStatus(HttpMethod.Get, "/api/spaces"));
        Assert.Equal(401, await script.GetStatus(HttpMethod.Get, "/api/spaces"));
        Assert.Equal(401, await user.GetStatus(HttpMethod.Post, "/api/session", new { email = "dani", TestApp.Password }));

        // The address may belong to someone else by now, so the old tokens end.
        await app.AddPerson("dani", "Dani");
        await app.SignIn("dani");
        Assert.Equal(401, await script.GetStatus(HttpMethod.Get, "/api/spaces"));
    }

    [Fact]
    public async Task Whoever_registered_with_an_address_of_the_directory_loses_the_account_to_its_owner()
    {
        var response = await app.Admin.Post($"/api/teams/{TestApp.Team}/invites", new { isOwner = false });
        var impostor = app.CreateVisitor();
        var account = new { name = "Impostor", email = "imre@example.org", password = "a password of their own", invite = response.GetText("invite") };
        await impostor.Post("/api/accounts", account);
        var token = await impostor.Post("/api/tokens", new { name = "script", canWrite = true });
        var script = app.CreateTokenUser(token.GetText("token"));
        await impostor.Post("/api/spaces", new { name = "Trap", slug = "trap", team = TestApp.Team });
        var openInvite = await impostor.Post("/api/spaces/trap/invites", new { role = "owner" });

        await app.AddPerson("imre", "Imre");
        var owner = await app.SignIn("imre");

        Assert.Equal("Imre", (await GetAccount(owner)).GetText("name"));
        Assert.Equal(401, await impostor.GetStatus(HttpMethod.Get, "/api/spaces"));
        Assert.Equal(401, await script.GetStatus(HttpMethod.Get, "/api/spaces"));
        Assert.Equal(401, await impostor.GetStatus(HttpMethod.Post, "/api/session", new { account.email, account.password }));
        var second = new { name = "Impostor", email = "impostor@example.org", account.password, invite = openInvite.GetText("invite") };
        Assert.Equal(403, await app.CreateVisitor().GetStatus(HttpMethod.Post, "/api/accounts", second));
    }

    [Fact]
    public async Task Whoever_leaves_loses_access_even_when_another_login_is_ambiguous()
    {
        await app.AddPerson("jani", "Jani");
        await app.SignIn("jani");
        await app.AddPerson("zoli", "Zoli");
        var leaver = await app.SignIn("zoli");
        await app.AddSecondEntry("jani");
        await app.DeletePerson("zoli");
        await app.SyncAccounts();
        await app.DeleteSecondEntry("jani");

        Assert.Equal(401, await leaver.GetStatus(HttpMethod.Get, "/api/spaces"));
    }

    [Fact]
    public async Task An_account_belongs_to_a_person_and_not_to_an_email_address()
    {
        await app.AddPerson("gabi", "Gabi");
        var account = await GetAccount(await app.SignIn("gabi"));
        await app.SetEmail("gabi", "gabi.new@example.org");
        Assert.Equal(account.GetText("userId"), (await GetAccount(await app.SignIn("gabi"))).GetText("userId"));

        // An email address from the directory must not give access to another person's account.
        await app.AddPerson("hugo", "Hugo");
        await app.SetEmail("hugo", "gabi@example.org");
        var signIn = new { email = "hugo", TestApp.Password };
        Assert.Equal(401, await app.CreateVisitor().GetStatus(HttpMethod.Post, "/api/session", signIn));
    }

    [Fact]
    public async Task Administrators_sign_in_with_the_directory_and_keep_their_password()
    {
        const string ownPassword = "a password of their own";
        var admin = await AddAccount("karl@example.org", ownPassword);
        await app.Admin.Post("/api/administrators", new { email = "karl@example.org" });
        await app.AddPerson("karl", "Karl");

        var account = await GetAccount(await app.SignIn("karl"));
        Assert.Equal((await GetAccount(admin)).GetText("userId"), account.GetText("userId"));
        Assert.True(account.GetProperty("isAdmin").GetBoolean());
        await app.CreateVisitor().Post("/api/session", new { email = "karl@example.org", password = ownPassword });

        // The address is given to someone else after the administrator has left.
        await app.DeletePerson("karl");
        await app.SyncAccounts();
        Assert.Equal(401, await admin.GetStatus(HttpMethod.Get, "/api/spaces"));
        await app.AddPerson("karl", "Another Karl");
        var successor = await GetAccount(await app.SignIn("karl"));
        Assert.False(successor.GetProperty("isAdmin").GetBoolean());
    }

    private async Task<TestUser> AddAccount(string email, string password)
    {
        var response = await app.Admin.Post($"/api/teams/{TestApp.Team}/invites", new { isOwner = false });
        var user = app.CreateVisitor();
        await user.Post("/api/accounts", new { name = email, email, password, invite = response.GetText("invite") });

        return user;
    }

    [Fact]
    public async Task Accounts_with_a_password_of_their_own_still_work()
    {
        var browser = app.CreateVisitor();
        await browser.Post("/api/session", new { app.Admin.Email, TestApp.Password });
    }

    [Fact]
    public async Task Connections_are_encrypted_and_certificates_checked()
    {
        await app.AddPerson("edit", "Edit");
        var tls = CreateSettings(app.TlsUrl, startTls: false);
        var startTls = CreateSettings(app.PlainUrl, startTls: true);

        // The directory has a self-signed certificate, which must be rejected.
        await Assert.ThrowsAnyAsync<Exception>(() => CheckPassword(tls));
        await Assert.ThrowsAnyAsync<Exception>(() => CheckPassword(startTls));

        tls.AcceptAnyCertificate = true;
        startTls.AcceptAnyCertificate = true;
        var personOverTls = await CheckPassword(tls);
        var personOverStartTls = await CheckPassword(startTls);
        Assert.Equal("Edit", personOverTls?.Name);
        Assert.Equal("Edit", personOverStartTls?.Name);
    }

    private static LdapSettings CreateSettings(string url, bool startTls)
    {
        return new LdapSettings
        {
            Name = "x",
            Url = url,
            StartTls = startTls,
            BindDn = LdapTestApp.AdminDn,
            BindPassword = LdapTestApp.AdminPassword,
            UserBaseDn = LdapTestApp.PeopleDn,
        };
    }

    private static Task<LdapPerson?> CheckPassword(LdapSettings settings)
    {
        var directory = new LdapDirectory(settings, NullLogger.Instance);

        return directory.CheckPasswordAsync("edit", TestApp.Password);
    }

    private static async Task<JsonElement> GetAccount(TestUser user)
    {
        var me = await user.Get("/api/me");

        return me.GetProperty("user");
    }

    private static async Task<(bool IsMember, bool IsOwner)> GetPlaceInTeam(TestUser user)
    {
        var teams = await user.Get("/api/teams");
        var team = teams.EnumerateArray().Single();

        return (team.GetProperty("isMember").GetBoolean(), team.GetProperty("isOwner").GetBoolean());
    }

    private static async Task<string> GetRole(TestUser user)
    {
        var spaces = await user.Get("/api/spaces");
        var space = spaces.EnumerateArray().Single(item => item.GetText("slug") == LdapTestApp.Space);

        return space.GetText("role");
    }
}
