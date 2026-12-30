using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using Npgsql;
using Server.Accounts;
using Server.Archives;
using Server.Blocks;
using Server.Comments;
using Server.WordExport;
using Server.Files;
using Server.GitSync;
using Server.Home;
using Server.Ldap;
using Server.Live;
using Server.Mcp;
using Server.Notes;
using Server.Pictures;
using Server.Publishing;
using Server.Search;
using Server.Shared;
using Server.ShareLinks;
using Server.Spaces;
using Server.Teams;

const int signInsPerMinute = 20;

// The usual networks of a reverse proxy on another computer or in Docker.
string[] privateNetworks = ["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7"];

// Requests with a file are slightly larger than the file.
const long requestOverhead = 1024 * 1024;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;

// ---- application services ----

services.Configure<Settings>(builder.Configuration);
services.AddSingleton(provider =>
{
    var settings = provider.GetRequiredService<IOptions<Settings>>().Value;

    return NpgsqlDataSource.Create(settings.Database);
});
services.AddScoped<Database>();
services.AddSingleton<SearchIndex>();
services.AddSingleton<Engine>();
services.AddSingleton<AddedBlocks>();

services.AddSingleton<AuditLog>();
services.AddScoped<AccountRepository>();
services.AddScoped<AccountService>();
services.AddSingleton<LdapDirectories>();
services.AddScoped<LdapAccountService>();
services.AddScoped<TeamRepository>();
services.AddScoped<TeamService>();
services.AddScoped<SpaceRepository>();
services.AddScoped<SpaceAccess>();
services.AddScoped<SpaceService>();
services.AddScoped<NoteRepository>();
services.AddScoped<NoteService>();
services.AddScoped<NoteChangePublisher>();
services.AddScoped<ShareLinkRepository>();
services.AddScoped<ShareLinkService>();
services.AddScoped<CommentRepository>();
services.AddScoped<CommentService>();
services.AddSingleton<FileStore>();
services.AddScoped<FileRepository>();
services.AddScoped<FileService>();
services.AddScoped<PictureRepository>();
services.AddScoped<PictureService>();
services.AddScoped<TemplateRepository>();
services.AddScoped<TemplateService>();
services.AddScoped<DocumentService>();
services.AddScoped<ArchiveService>();
services.AddScoped<HomeRepository>();
services.AddScoped<SearchRepository>();
services.AddScoped<SearchService>();
services.AddSingleton<GitHosts>();
services.AddScoped<GitConnectionRepository>();
services.AddScoped<GitBranchRules>();
services.AddScoped<UncommittedPageRepository>();
services.AddScoped<GitConnectionService>();
services.AddScoped<GitFetchService>();
services.AddScoped<GitPageUpdater>();
services.AddScoped<GitCommitService>();
services.AddScoped<GitConflictService>();
services.AddScoped<SiteRepository>();
services.AddScoped<SiteService>();
services.AddScoped<SiteSource>();
services.AddSingleton<ThisServerTarget>();
services.AddSingleton<SiteTargets>();

// ---- background services ----

// Registered twice, so that other classes can get the running instance.
services.AddSingleton<NoteChangeListener>();
services.AddHostedService(provider => provider.GetRequiredService<NoteChangeListener>());
services.AddSingleton<SiteGenerators>();
services.AddHostedService<SiteBuilder>();
services.AddSingleton<CleanupWorker>();
services.AddHostedService(provider => provider.GetRequiredService<CleanupWorker>());
services.AddHostedService<LdapSyncWorker>();
services.AddHostedService<GitSyncWorker>();

// ---- controllers ----

services.AddHttpContextAccessor();
services.AddProblemDetails();
services.AddExceptionHandler<ApiExceptionHandler>();
services
    .AddControllers(options => options.ModelMetadataDetailsProviders.Add(new KeepEmptyStringsMetadataProvider()))
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));

        // Requests with missing or null values for required properties get a 400.
        options.JsonSerializerOptions.RespectNullableAnnotations = true;
        options.JsonSerializerOptions.RespectRequiredConstructorParameters = true;
    });

// ---- authentication and limits ----

services
    .AddAuthentication(CallerAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, CallerAuthenticationHandler>(CallerAuthenticationHandler.SchemeName, configureOptions: null);
services.AddAuthorization();

// Slows down password guessing.
services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AccountsController.SignInRateLimit, httpContext =>
    {
        var address = httpContext.Connection.RemoteIpAddress?.ToString() ?? "";

        return RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = signInsPerMinute,
            Window = TimeSpan.FromMinutes(1),
        });
    });
});

services.AddOptions<ForwardedHeadersOptions>().Configure<IOptions<Settings>>((options, settings) =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // ASP.NET Core already trusts the loopback addresses.
    var networks = settings.Value.Proxies.Length > 0 ? settings.Value.Proxies : privateNetworks;
    foreach (var network in networks)
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

builder.WebHost.ConfigureKestrel((context, options) =>
{
    var maxFileSize = context.Configuration.GetValue(nameof(Settings.MaxFileSize), new Settings().MaxFileSize);
    options.Limits.MaxRequestBodySize = maxFileSize + requestOverhead;
});

// ---- MCP ----

services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation { Name = Product.Current.Command, Version = Product.Current.Version };
        options.ServerInstructions = NoteTools.Instructions;
    })
    .WithHttpTransport(options => options.Stateless = true)
    .WithRequestFilters(filters => filters.AddCallToolFilter(McpApiExceptionFilter.Wrap))
    .WithTools<NoteTools>();

var app = builder.Build();
await Migrations.RunAsync(app.Services.GetRequiredService<NpgsqlDataSource>());

// "Server set-password <email>" resets a forgotten password.
if (args.Length == 2 && args[0] == "set-password")
{
    await using var scope = app.Services.CreateAsyncScope();
    var accountService = scope.ServiceProvider.GetRequiredService<AccountService>();
    var newPassword = await accountService.ResetPasswordAsync(email: args[1]);
    Console.WriteLine("The new password: " + newPassword);
    return;
}

// "Server add-administrator <email>" helps when no administrator can sign in any more.
if (args.Length == 2 && args[0] == "add-administrator")
{
    await using var scope = app.Services.CreateAsyncScope();
    var accountService = scope.ServiceProvider.GetRequiredService<AccountService>();
    var user = await accountService.AddAdministratorAsync(email: args[1]);
    Console.WriteLine($"{user.Email} is an administrator now.");
    return;
}

// Not for the commands above, which may run without the settings of the server.
await app.Services.GetRequiredService<SearchIndex>().UpdateAsync();

// ---- request pipeline ----

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();
app.UseCompressedFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = file =>
    {
        // The build puts a hash in the names of the files in assets/, but not in the others.
        var hasHashInName = file.Context.Request.Path.StartsWithSegments("/assets");
        file.Context.Response.Headers.CacheControl = hasHashInName ? CacheControl.Forever : CacheControl.Revalidate;
    },
});
app.UseAddedBlocks();
app.UseRouting();
app.UseSessionOnlyFromOwnPages();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();
app.MapMcp("/mcp").RequireAuthorization();
app.MapGet("/health", async (Database database) =>
{
    var isDatabaseWorking = await database.QueryFirstOrDefaultAsync<int>("select 1") == 1;

    return isDatabaseWorking ? "ok" : "no database";
});

// Without this, a wrong address in the API would return the web app.
app.MapFallback("/api/{**path}", () => { throw new NotFoundException("There is nothing at this address."); }).RequireAuthorization();

// All other addresses belong to the web app. Addresses of pages need the other two lines,
// because the first one ignores paths that look like a file, such as a page named v1.2.
app.MapFallbackToFile("index.html");
app.MapFallbackToFile("/s/{**path}", "index.html");
app.MapFallbackToFile("/shared/{**path}", "index.html");

app.Run();
