using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Server.Tests;

public sealed class McpTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task An_agent_reads_and_edits_pages_under_the_name_of_its_token()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "one two two");
        var token = await AddToken();

        Assert.Contains("write_note", await SendMcpRequest(token, "tools/list", new { }));
        Assert.Contains("one two two", await CallTool(token, "read_note", new { space, path = "a.md" }));
        Assert.Contains("more than once", await CallTool(token, "edit_note", new { space, path = "a.md", old_text = "two", new_text = "x" }));
        Assert.Contains("never closed", await CallTool(token, "edit_note", new { space, path = "a.md", old_text = "one", new_text = ":::tabs\n### A\n" }));
        Assert.Contains("has changed since", await CallTool(token, "write_note", new { space, path = "a.md", text = "x", base_version = 1 }));

        var versions = await app.Admin.Get($"/api/spaces/{space}/versions/a.md");
        Assert.Equal(["Claude", ""], versions.GetFromEach("tokenName"));
    }

    [Fact]
    public async Task An_agent_lists_a_space_folder_by_folder()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "start.md", "# Start\n\nWhere to begin.");
        await app.Admin.SaveNote(space, "guides/quests.md", "# Quests");
        await app.Admin.SaveNote(space, "guides/api/events.md", "# Events");
        await app.Admin.SaveNote(space, "guides-old/quests.md", "# Old quests");
        var token = await AddToken();

        var top = await CallTool(token, "list_notes", new { space });
        Assert.Contains("Where to begin.", top);
        Assert.Contains("""{"path":"guides","pageCount":2},{"path":"guides-old","pageCount":1}""", Unescape(top));
        Assert.DoesNotContain("quests.md", top);

        var guides = Unescape(await CallTool(token, "list_notes", new { space, folder = "guides/" }));
        Assert.Contains("""{"path":"guides/api","pageCount":1}""", guides);
        Assert.Contains("guides/quests.md", guides);
        Assert.DoesNotContain("events.md", guides);
        Assert.DoesNotContain("guides-old", guides);

        Assert.Contains("There is no folder guide.", await CallTool(token, "list_notes", new { space, folder = "guide" }));
    }

    [Fact]
    public async Task An_agent_gets_the_pages_of_a_big_folder_in_portions()
    {
        var space = await app.AddSpace();
        foreach (var number in Enumerable.Range(100, 103))
        {
            await app.Admin.SaveNote(space, $"{number}.md", "");
        }

        var token = await AddToken();

        var first = Unescape(await CallTool(token, "list_notes", new { space }));
        Assert.Contains("199.md", first);
        Assert.DoesNotContain("200.md", first);
        Assert.Contains("\"more_pages\":3", first);

        var rest = Unescape(await CallTool(token, "list_notes", new { space, skip = 100 }));
        Assert.DoesNotContain("199.md", rest);
        Assert.Contains("202.md", rest);
        Assert.Contains("\"more_pages\":0", rest);
    }

    [Fact]
    public async Task Nobody_gets_in_without_a_token()
    {
        using var response = await app.CreateClient().PostAsJsonAsync("/mcp", new { }, TestContext.Current.CancellationToken);
        Assert.Equal(401, (int)response.StatusCode);
    }

    private async Task<string> AddToken()
    {
        var response = await app.Admin.Post("/api/tokens", new { name = "Claude", canWrite = true });

        return response.GetText("token");
    }

    /// <summary>The result of a tool is JSON in a text of the answer.</summary>
    private static string Unescape(string answer)
    {
        return answer.Replace("\\u0022", "\"").Replace("\\\"", "\"");
    }

    private Task<string> CallTool(string token, string name, object arguments)
    {
        return SendMcpRequest(token, "tools/call", new { name, arguments });
    }

    private async Task<string> SendMcpRequest(string token, string method, object parameters)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");

        using var response = await app.CreateClient().SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, text);

        return text;
    }
}
