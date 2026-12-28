using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Server.Files;

namespace Server.Tests;

public sealed class FileTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly byte[] Picture = [1, 2, 3, 4, 5];

    [Fact]
    public async Task Post_never_replaces_a_file_but_put_does()
    {
        var space = await app.AddSpace();
        var address = $"/api/spaces/{space}/files/guides/_assets/p.png";

        var file = await app.Admin.Post(address, Picture);
        Assert.Equal("guides/_assets/p.png", file.GetText("path"));
        var sameFile = await app.Admin.Post(address, Picture);
        Assert.Equal("guides/_assets/p.png", sameFile.GetText("path"));
        var otherFile = await app.Admin.Post(address, new byte[] { 9 });
        Assert.Equal("guides/_assets/p-2.png", otherFile.GetText("path"));

        await app.Admin.Put(address, new byte[] { 7 });
        Assert.Equal([7], await app.Admin.Download(address));

        // Files must be in a folder named _assets.
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/files/p.png", Picture));
    }

    [Fact]
    public async Task The_same_file_can_arrive_many_times_at_once()
    {
        var space = await app.AddSpace();
        for (var round = 0; round < 20; round++)
        {
            var content = Encoding.UTF8.GetBytes($"The same in round {round}");
            var uploads = Enumerable.Range(0, 8)
                .Select(number => app.Admin.Post($"/api/spaces/{space}/files/_assets/{round}-{number}.png", content));
            await Task.WhenAll(uploads);
        }
    }

    [Fact]
    public async Task Downloads_support_ranges_and_can_not_run_scripts()
    {
        var space = await app.AddSpace();
        var address = $"/api/spaces/{space}/files/_assets/x.svg";
        await app.Admin.Post(address, Picture);

        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.Range = new RangeHeaderValue(from: 1, to: 2);
        using var response = await app.Admin.Client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(206, (int)response.StatusCode);
        Assert.Equal([2, 3], await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        Assert.StartsWith("sandbox;", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task The_cleanup_deletes_only_files_that_no_version_ever_used()
    {
        var space = await app.AddSpace();
        foreach (var name in new[] { "shown", "before", "never" })
        {
            await app.Admin.Post($"/api/spaces/{space}/files/_assets/{name}.png", Encoding.UTF8.GetBytes(name));
        }

        await app.Admin.SaveNote(space, "a.md", "![x](_assets/before.png)");
        await app.Admin.SaveNote(space, "a.md", "![x](_assets/shown.png)", baseVersion: 1);

        var cleanupWorker = app.Services.GetRequiredService<CleanupWorker>();
        await cleanupWorker.CleanUpAsync(trashRetention: TimeSpan.FromDays(1), unusedFileRetention: TimeSpan.Zero);

        var files = await app.Admin.Get($"/api/spaces/{space}/files");
        Assert.Equal(["_assets/before.png", "_assets/shown.png"], files.GetFromEach("path"));
        Assert.Equal(200, await app.Admin.GetStatus(HttpMethod.Get, $"/api/spaces/{space}/files/_assets/before.png"));
    }
}
