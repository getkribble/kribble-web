using System.Net;
using System.Net.ServerSentEvents;
using System.Text.Json;

namespace Server.Tests;

public sealed class LiveUpdateTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task A_browser_gets_the_changes_of_the_space_it_has_open()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var space = await app.AddSpace();
        var otherSpace = await app.AddSpace();

        using var response = await app.Admin.Client.GetAsync(
            $"/api/spaces/{space}/live", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var events = SseParser.Create(stream).EnumerateAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        Assert.True(await events.MoveNextAsync());
        Assert.Equal("ready", events.Current.EventType);

        await app.Admin.SaveNote(otherSpace, "not-here.md", "x");
        await app.Admin.SaveNote(space, "a.md", "x");
        await app.Admin.SaveNote(space, "a.md", "y", baseVersion: 1);
        await app.Admin.Delete($"/api/spaces/{space}/notes/a.md");
        var trash = await app.Admin.Get($"/api/spaces/{space}/trash");
        await app.Admin.Post($"/api/spaces/{space}/trash/{trash[0].GetText("id")}/restore", new { });

        // Two saves, the deletion with version 0, and the restored page.
        foreach (var expectedVersion in new[] { 1, 2, 0, 2 })
        {
            var hasEvent = await events.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            Assert.True(hasEvent);
            var change = JsonDocument.Parse(events.Current.Data).RootElement;
            Assert.Equal("a.md", change.GetText("path"));
            Assert.Equal(expectedVersion, change.GetNumber("version"));
        }
    }

    [Fact]
    public async Task Open_pages_do_not_use_up_the_database_connections()
    {
        const int moreThanAllConnections = 20;

        var cancellationToken = TestContext.Current.CancellationToken;
        var address = $"/api/spaces/{await app.AddSpace()}/live";
        var responses = await Task.WhenAll(Enumerable.Range(0, moreThanAllConnections)
            .Select(_ => app.Admin.Client.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        await app.Admin.Get("/api/spaces");
        Array.ForEach(responses, response => response.Dispose());
    }

    [Fact]
    public async Task A_client_that_takes_only_events_gets_the_status_of_an_error()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/spaces/not-there/live");
        request.Headers.Accept.ParseAdd("text/event-stream");

        using var response = await app.Admin.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
