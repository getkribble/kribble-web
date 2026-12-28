using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Server.Tests;

/// <summary>
/// The part of Cloudflare's API that publishing uses, including the errors for wrong tokens and unknown Workers.
/// </summary>
public sealed class FakeCloudflare : IAsyncDisposable
{
    public const string Account = "acc";
    public const string ApiToken = "a token for the fake";

    /// <summary>Authorizes uploads instead of the API token.</summary>
    private const string UploadToken = "a jwt to upload";

    /// <summary>Authorizes a new version. Only the response to the last upload contains it.</summary>
    private const string CompletionToken = "a jwt to deploy";

    private const string AccountPath = $"/accounts/{Account}/workers";

    /// <summary>Makes two files need two requests.</summary>
    private const int BucketSize = 1;

    private const int HashLength = 32;

    private readonly WebApplication app;

    /// <summary>The text of each uploaded file, by its hash.</summary>
    private readonly ConcurrentDictionary<string, string> assets = [];

    /// <summary>The hash of each file by its path, for each Worker. Null before the first deployment.</summary>
    private readonly ConcurrentDictionary<string, Dictionary<string, string>?> workers = [];

    private Dictionary<string, string> manifest = [];
    private HashSet<string> missingHashes = [];

    private FakeCloudflare(WebApplication app)
    {
        this.app = app;
    }

    public string Address => app.Urls.First();
    public int AssetCount => assets.Count;
    public ICollection<string> WorkerNames => workers.Keys;

    public Dictionary<string, string> GetPages(string workerName)
    {
        return workers[workerName]!.ToDictionary(file => file.Key, file => assets[file.Value]);
    }

    public static async Task<FakeCloudflare> Start()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var cloudflare = new FakeCloudflare(builder.Build());
        cloudflare.MapEndpoints();
        await cloudflare.app.StartAsync();

        return cloudflare;
    }

    private void MapEndpoints()
    {
        app.MapGet(AccountPath + "/subdomain", GetSubdomain);
        app.MapPost(AccountPath + "/workers", CreateWorker);
        app.MapGet(AccountPath + "/workers/{name}", GetWorker);
        app.MapDelete(AccountPath + "/workers/{name}", DeleteWorker);
        app.MapPost(AccountPath + "/scripts/{name}/assets-upload-session", StartUpload);
        app.MapPost(AccountPath + "/assets/upload", UploadAssets);
        app.MapPut(AccountPath + "/scripts/{name}", Deploy);
    }

    private static IResult GetSubdomain(HttpRequest request)
    {
        return HasToken(request, ApiToken) ? Success(new { subdomain = "our-company" }) : AuthenticationError();
    }

    private IResult CreateWorker(HttpRequest request, JsonElement body)
    {
        if (!HasToken(request, ApiToken))
        {
            return AuthenticationError();
        }

        Assert.True(body.GetProperty("subdomain").GetProperty("enabled").GetBoolean());
        var name = body.GetText("name");
        workers[name] = null;

        return Success(DescribeWorker(name));
    }

    private IResult GetWorker(HttpRequest request, string name)
    {
        if (!HasToken(request, ApiToken))
        {
            return AuthenticationError();
        }

        return workers.ContainsKey(name) ? Success(DescribeWorker(name)) : WorkerNotFound();
    }

    private IResult DeleteWorker(HttpRequest request, string name)
    {
        if (!HasToken(request, ApiToken))
        {
            return AuthenticationError();
        }

        return workers.TryRemove(name, out _) ? Success(null) : WorkerNotFound();
    }

    private IResult StartUpload(HttpRequest request, string name, JsonElement body)
    {
        if (!HasToken(request, ApiToken))
        {
            return AuthenticationError();
        }

        if (!workers.ContainsKey(name))
        {
            return WorkerNotFound();
        }

        manifest = [];
        foreach (var file in body.GetProperty("manifest").EnumerateObject())
        {
            Assert.StartsWith("/", file.Name);
            Assert.True(file.Value.GetProperty("size").GetInt64() > 0);
            var hash = file.Value.GetText("hash");
            Assert.Equal(HashLength, hash.Length);
            manifest[file.Name] = hash;
        }

        missingHashes = manifest.Values.Where(hash => !assets.ContainsKey(hash)).ToHashSet();
        var jwt = missingHashes.Count == 0 ? CompletionToken : UploadToken;

        return Success(new { jwt, buckets = missingHashes.Chunk(BucketSize) });
    }

    private async Task<IResult> UploadAssets(HttpRequest request)
    {
        if (!HasToken(request, UploadToken))
        {
            return AuthenticationError();
        }

        Assert.Equal("true", request.Query["base64"]);
        var form = await request.ReadFormAsync();
        foreach (var file in form.Files)
        {
            Assert.NotEmpty(file.ContentType);
            using var reader = new StreamReader(file.OpenReadStream());
            var content = Convert.FromBase64String(await reader.ReadToEndAsync());
            assets[file.Name] = Encoding.UTF8.GetString(content);
            missingHashes.Remove(file.Name);
        }

        return missingHashes.Count == 0
            ? Success(new { jwt = CompletionToken }, StatusCodes.Status201Created)
            : Success(new { }, StatusCodes.Status202Accepted);
    }

    private async Task<IResult> Deploy(HttpRequest request, string name)
    {
        if (!HasToken(request, ApiToken))
        {
            return AuthenticationError();
        }

        var form = await request.ReadFormAsync();
        var metadata = JsonDocument.Parse(form["metadata"].ToString()).RootElement.GetProperty("assets");
        Assert.Equal(CompletionToken, metadata.GetText("jwt"));
        Assert.Equal("404-page", metadata.GetProperty("config").GetText("not_found_handling"));
        workers[name] = manifest;

        return Success(null);
    }

    private static bool HasToken(HttpRequest request, string token)
    {
        return request.Headers.Authorization == "Bearer " + token;
    }

    private object DescribeWorker(string name)
    {
        var isDeployed = workers[name] is not null;

        return new { name, deployed_on = isDeployed ? "2026-12-27T12:00:00Z" : null };
    }

    private static IResult Success(object? result, int statusCode = StatusCodes.Status200OK)
    {
        return Results.Json(new { success = true, errors = Array.Empty<object>(), result }, statusCode: statusCode);
    }

    private static IResult AuthenticationError()
    {
        return Failure(StatusCodes.Status403Forbidden, code: 10000, "Authentication error");
    }

    private static IResult WorkerNotFound()
    {
        return Failure(StatusCodes.Status404NotFound, code: 10007, "This Worker does not exist on your account.");
    }

    private static IResult Failure(int statusCode, int code, string message)
    {
        var errors = new[] { new { code, message } };

        return Results.Json(new { success = false, errors, result = (object?)null }, statusCode: statusCode);
    }

    public ValueTask DisposeAsync()
    {
        return app.DisposeAsync();
    }
}
