using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Tests;

public sealed class EngineTests : IDisposable
{
    private readonly string scriptFile = Path.GetTempFileName() + ".mjs";

    /// <summary>Runs a script in place of the engine. Its variable "request" has the current request.</summary>
    private Engine CreateEngine(string answerScript)
    {
        File.WriteAllText(scriptFile, $$"""
            import { createInterface } from 'node:readline'
            const answer = (id, result) => console.log(JSON.stringify({ id, result }))
            for await (const line of createInterface({ input: process.stdin })) {
              const request = JSON.parse(line)
              {{answerScript}}
            }
            """);
        var settings = new Settings
        {
            Engine = scriptFile,
            NodeProgram = Environment.GetEnvironmentVariable("NODE_PROGRAM") ?? "node",
        };

        return new Engine(Options.Create(settings), NullLogger<Engine>.Instance);
    }

    [Fact]
    public async Task It_starts_again_after_it_ended()
    {
        using var engine = CreateEngine("""
            if (request.params.path === 'bad.md') process.exit(1)
            answer(request.id, { title: request.params.path, text: '' })
            """);

        Assert.Equal("a.md", (await engine.ReadPageAsync("a.md", "")).Title);
        await Assert.ThrowsAsync<EngineEndedException>(() => engine.ReadPageAsync("bad.md", ""));
        Assert.Equal("b.md", (await engine.ReadPageAsync("b.md", "")).Title);
    }

    [Fact]
    public async Task A_page_that_takes_forever_does_not_stop_the_others()
    {
        using var engine = CreateEngine("""
            while (request.params.path === 'bad.md') {}
            answer(request.id, { title: request.params.path, text: '' })
            """);

        _ = engine.ReadPageAsync("bad.md", "");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        var page = await engine.ReadPageAsync("a.md", "").WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal("a.md", page.Title);
    }

    [Fact]
    public async Task It_gives_up_on_a_page_that_takes_forever()
    {
        using var engine = CreateEngine("while (true) {}");

        await Assert.ThrowsAsync<TimeoutException>(() => engine.ReadPageAsync("bad.md", ""));
    }

    [Fact]
    public async Task It_updates_the_links_of_many_pages_in_small_portions()
    {
        using var engine = CreateEngine("""
            const { pages } = request.params
            answer(request.id, pages.map(({ path }) => ({ path, text: `${pages.length}` })))
            """);
        var pages = Enumerable.Range(0, 250).Select(i => new PageText($"{i}.md", ""));

        var relinkedPages = await engine.RelinkAsync(new Dictionary<string, string>(), pages);

        Assert.Equal(Enumerable.Range(0, 250).Select(i => $"{i}.md"), relinkedPages.Select(page => page.Path));
        Assert.Equal(["100", "50"], relinkedPages.Select(page => page.Text).Distinct());
    }

    [Fact]
    public async Task Many_requests_at_once_get_their_own_answers()
    {
        using var engine = CreateEngine("""
            const { path } = request.params
            setTimeout(() => answer(request.id, { title: path, text: '' }), path === '0' ? 100 : 0)
            """);

        var pages = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => engine.ReadPageAsync($"{i}", "")));

        Assert.Equal(Enumerable.Range(0, 20).Select(i => $"{i}"), pages.Select(page => page.Title));
    }

    [Fact]
    public async Task It_never_uses_blocks_that_somebody_installed_for_themselves()
    {
        // An empty variable means no blocks. Without it, the engine looks in the home folder.
        using var engine = CreateEngine("answer(request.id, { title: JSON.stringify(process.env.KRIBBLE_BLOCKS), text: '' })");

        Assert.Equal("\"\"", (await engine.ReadPageAsync("a.md", "")).Title);
    }

    [Fact]
    public async Task It_says_when_it_is_missing()
    {
        var settings = new Settings { Engine = "gone.mjs" };
        using var engine = new Engine(Options.Create(settings), NullLogger<Engine>.Instance);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.ReadPageAsync("a.md", ""));

        Assert.Contains("gone.mjs", exception.Message);
    }

    public void Dispose()
    {
        File.Delete(scriptFile);
    }
}
