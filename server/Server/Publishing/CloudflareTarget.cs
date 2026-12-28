using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Server.Files;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// Publishes each site as a Cloudflare Worker with static files only, as described in
/// https://developers.cloudflare.com/workers/static-assets/direct-upload/: send the list of
/// all files, upload the requested ones, and deploy the result as a new version of the Worker.
/// </summary>
public sealed class CloudflareTarget(TargetSettings settings) : ISiteTarget
{
    private const long MaxFileSize = 25 * 1024 * 1024;
    private const int AssetHashLength = 32;

    /// <summary>Path is the address in the site, and File the path on disk.</summary>
    private sealed record Asset(string Path, string Hash, string File, long Size);

    private sealed record ApiResponse<T>(bool Success, ApiError[]? Errors, T? Result);
    private sealed record ApiError(int Code, string Message);

    /// <summary>DeployedOn is null when the Worker was never deployed.</summary>
    private sealed record Worker([property: JsonPropertyName("deployed_on")] DateTime? DeployedOn);

    private sealed record AccountSubdomain(string Subdomain);

    /// <summary>
    /// Buckets are the hashes of the files that Cloudflare needs, grouped by upload
    /// request. Without buckets, the token already is the one for the new version.
    /// </summary>
    private sealed record UploadSession(string Jwt, List<List<string>>? Buckets);

    /// <summary>Only the response to the last bucket has a token: the one for the new version.</summary>
    private sealed record UploadResult(string? Jwt);

    private readonly HttpClient httpClient = CreateHttpClient();

    private string AccountPath => $"/accounts/{settings.Account}/workers";

    private static HttpClient CreateHttpClient()
    {
        // The client lives as long as the server. New connections pick up changes in DNS.
        var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(10) };
        var httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(2) };
        httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(Product.Current.Command, Product.Current.Version));

        return httpClient;
    }

    private string GetWorkerName(Site site)
    {
        return settings.Prefix + site.Slug;
    }

    public async Task<string> GetAddressAsync(Site site, CancellationToken cancellationToken)
    {
        if (settings.Address != "")
        {
            return settings.GetSiteAddress(site.Slug);
        }

        var account = await SendAsync<AccountSubdomain>(
            HttpMethod.Get, $"{AccountPath}/subdomain", settings.Token, content: null, cancellationToken);

        return $"https://{GetWorkerName(site)}.{account!.Subdomain}.workers.dev/";
    }

    public async Task PublishAsync(Site site, string buildFolder, CancellationToken cancellationToken)
    {
        var assets = GetAssets(buildFolder);
        var tooLargeAsset = assets.Find(asset => asset.Size > MaxFileSize);
        if (tooLargeAsset is not null)
        {
            throw new InvalidRequestException($"{tooLargeAsset.Path} is larger than 25 MB, the limit of Cloudflare.");
        }

        await EnsureWorkerAsync(site, cancellationToken);
        var workerName = GetWorkerName(site);
        var assetsToken = await UploadMissingAssetsAsync(workerName, assets, cancellationToken);
        await DeployAsync(workerName, assetsToken, cancellationToken);
    }

    public async Task UnpublishAsync(Site site, CancellationToken cancellationToken)
    {
        var workerName = GetWorkerName(site);
        var worker = await FindWorkerAsync(workerName, cancellationToken);
        if (worker is not null && IsOurs(worker, site))
        {
            await SendAsync<object>(HttpMethod.Delete, $"{AccountPath}/workers/{workerName}", settings.Token, content: null, cancellationToken);
        }
    }

    /// <summary>
    /// False when the Worker has content but the site was never published: it then
    /// belongs to something else with the same name.
    /// </summary>
    private static bool IsOurs(Worker worker, Site site)
    {
        return site.Build > 0 || worker.DeployedOn is null;
    }

    private async Task EnsureWorkerAsync(Site site, CancellationToken cancellationToken)
    {
        var workerName = GetWorkerName(site);
        var worker = await FindWorkerAsync(workerName, cancellationToken);
        if (worker is null)
        {
            await CreateWorkerAsync(workerName, cancellationToken);
        }
        else if (!IsOurs(worker, site))
        {
            throw new InvalidRequestException($"Cloudflare already has a Worker {workerName} that wasn't created by this server. Choose another address.");
        }
    }

    private async Task<Worker?> FindWorkerAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return await SendAsync<Worker>(HttpMethod.Get, $"{AccountPath}/workers/{name}", settings.Token, content: null, cancellationToken);
        }
        catch (CloudflareException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private async Task CreateWorkerAsync(string name, CancellationToken cancellationToken)
    {
        // A site with its own domain shouldn't have a second address.
        var isOnWorkersDev = settings.Address == "";
        var content = JsonContent.Create(new
        {
            name,
            subdomain = new { enabled = isOnWorkersDev, previews_enabled = false },
        });

        await SendAsync<object>(HttpMethod.Post, $"{AccountPath}/workers", settings.Token, content, cancellationToken);
    }

    /// <summary>
    /// Uploads the files that Cloudflare needs. Returns the token for all files of the
    /// site, including those that were uploaded before.
    /// </summary>
    private async Task<string> UploadMissingAssetsAsync(string workerName, List<Asset> assets, CancellationToken cancellationToken)
    {
        var manifest = assets.ToDictionary(asset => asset.Path, asset => new { hash = asset.Hash, size = asset.Size });
        var session = await SendAsync<UploadSession>(
            HttpMethod.Post, $"{AccountPath}/scripts/{workerName}/assets-upload-session", settings.Token,
            JsonContent.Create(new { manifest }), cancellationToken);

        var assetsToken = session!.Jwt;
        var assetsByHash = assets.DistinctBy(asset => asset.Hash).ToDictionary(asset => asset.Hash);
        foreach (var hashes in session.Buckets ?? [])
        {
            var bucket = hashes.Select(hash => assetsByHash[hash]);
            var result = await UploadAsync(bucket, session.Jwt, cancellationToken);
            assetsToken = result?.Jwt ?? assetsToken;
        }

        return assetsToken;
    }

    private async Task<UploadResult?> UploadAsync(IEnumerable<Asset> bucket, string uploadToken, CancellationToken cancellationToken)
    {
        var content = new MultipartFormDataContent();
        foreach (var asset in bucket)
        {
            var base64 = Convert.ToBase64String(await File.ReadAllBytesAsync(asset.File, cancellationToken));
            var part = new StringContent(base64);
            // Cloudflare serves the file with this type.
            part.Headers.ContentType = MediaTypeHeaderValue.Parse(FileContentType.FromPath(asset.File));
            content.Add(part, asset.Hash, asset.Hash);
        }

        return await SendAsync<UploadResult>(
            HttpMethod.Post, $"{AccountPath}/assets/upload?base64=true", uploadToken, content, cancellationToken);
    }

    private async Task DeployAsync(string workerName, string assetsToken, CancellationToken cancellationToken)
    {
        var metadata = new
        {
            assets = new
            {
                jwt = assetsToken,
                config = new
                {
                    // guides/setup.html is at /guides/setup, and guides/index.html at /guides/.
                    html_handling = "auto-trailing-slash",
                    not_found_handling = "404-page",
                },
            },
        };
        var content = new MultipartFormDataContent { { JsonContent.Create(metadata), "metadata" } };

        await SendAsync<object>(HttpMethod.Put, $"{AccountPath}/scripts/{workerName}", settings.Token, content, cancellationToken);
    }

    /// <summary>
    /// Returns the result of the response. Throws a <see cref="CloudflareException"/>
    /// when the request wasn't successful.
    /// </summary>
    private async Task<T?> SendAsync<T>(
        HttpMethod method, string path, string token, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, settings.Api + path) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        var apiResponse = ParseResponse<T>(json);
        if (apiResponse is not null && apiResponse.Success)
        {
            return apiResponse.Result;
        }

        var message = new StringBuilder($"Cloudflare answered {(int)response.StatusCode}");
        if (apiResponse?.Errors is { Length: > 0 } errors)
        {
            message.Append(": ").AppendJoin("; ", errors.Select(error => $"{error.Message} ({error.Code})"));
        }

        throw new CloudflareException(response.StatusCode, message.ToString());
    }

    /// <summary>
    /// Null when the response isn't JSON. It then comes from a proxy in between, and only its status is useful.
    /// </summary>
    private static ApiResponse<T>? ParseResponse<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<ApiResponse<T>>(json, JsonSerializerOptions.Web);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static List<Asset> GetAssets(string folder)
    {
        var assets = new List<Asset>();
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            var path = "/" + Path.GetRelativePath(folder, file).Replace('\\', '/');
            var size = new FileInfo(file).Length;
            assets.Add(new Asset(path, HashAsset(file), file, size));
        }

        return assets;
    }

    /// <summary>
    /// The hash that identifies a file at Cloudflare: 32 characters that depend on the contents and the extension.
    /// </summary>
    private static string HashAsset(string file)
    {
        var extension = Path.GetExtension(file).TrimStart('.');

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(File.ReadAllBytes(file));
        hash.AppendData(Encoding.UTF8.GetBytes(extension));

        return Convert.ToHexStringLower(hash.GetHashAndReset())[..AssetHashLength];
    }

    private sealed class CloudflareException(HttpStatusCode statusCode, string message) : Exception(message)
    {
        public HttpStatusCode StatusCode => statusCode;
    }
}
