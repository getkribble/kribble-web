using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Server.Shared;

namespace Server.Tests;

public sealed class CompressedFilesTests : IAsyncLifetime
{
    private readonly string webFolder = Directory.CreateTempSubdirectory("web-").FullName;
    private WebApplication app = null!;

    public async ValueTask InitializeAsync()
    {
        var assets = Directory.CreateDirectory(Path.Combine(webFolder, "assets")).FullName;
        await File.WriteAllTextAsync(Path.Combine(assets, "app.js"), "plain");
        await File.WriteAllTextAsync(Path.Combine(assets, "app.js.br"), "compressed");
        await File.WriteAllTextAsync(Path.Combine(assets, "font.woff2"), "font");

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = webFolder });
        builder.WebHost.UseTestServer();
        app = builder.Build();
        app.UseCompressedFiles();
        app.UseStaticFiles();
        await app.StartAsync();
    }

    [Theory]
    [InlineData("/assets/app.js", "gzip, br", "compressed", "br")]
    [InlineData("/assets/app.js", "gzip", "plain", null)]
    [InlineData("/assets/font.woff2", "gzip, br", "font", null)]
    public async Task Only_browsers_that_accept_it_get_the_compressed_file(
        string path, string accepted, string content, string? encoding)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept-Encoding", accepted);

        using var response = await app.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(content, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(encoding, response.Content.Headers.ContentEncoding.SingleOrDefault());
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
        Directory.Delete(webFolder, recursive: true);
    }
}
