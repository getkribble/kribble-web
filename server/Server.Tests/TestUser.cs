using System.Net.Http.Json;
using System.Text.Json;

namespace Server.Tests;

/// <summary>
/// An HTTP client, usually for a signed-in user. All methods except <see cref="GetStatus"/>
/// and <see cref="Send"/> fail the test when the server refuses the request.
/// </summary>
public sealed class TestUser(HttpClient client, string name, string email)
{
    public HttpClient Client => client;
    public string Name => name;
    public string Email => email;

    public Task<JsonElement> Get(string address)
    {
        return SendAndReadJson(HttpMethod.Get, address, body: null);
    }

    public Task<JsonElement> Post(string address, object body)
    {
        return SendAndReadJson(HttpMethod.Post, address, body);
    }

    public Task<JsonElement> Put(string address, object body)
    {
        return SendAndReadJson(HttpMethod.Put, address, body);
    }

    public Task<JsonElement> Delete(string address)
    {
        return SendAndReadJson(HttpMethod.Delete, address, body: null);
    }

    public Task<JsonElement> SaveNote(string space, string path, string text, int baseVersion = 0)
    {
        return Put($"/api/spaces/{space}/notes/{path}", new { text, baseVersion });
    }

    public async Task<string> GetNoteText(string space, string path)
    {
        var note = await Get($"/api/spaces/{space}/notes/{path}");

        return note.GetText("text");
    }

    public Task<byte[]> Download(string address)
    {
        return client.GetByteArrayAsync(address, TestContext.Current.CancellationToken);
    }

    /// <summary>The status code of the response, for requests that the server may refuse.</summary>
    public async Task<int> GetStatus(HttpMethod method, string address, object? body = null)
    {
        using var response = await Send(method, address, body);

        return (int)response.StatusCode;
    }

    /// <summary>Sends bytes unchanged, and any other body as JSON.</summary>
    public async Task<HttpResponseMessage> Send(HttpMethod method, string address, object? body = null)
    {
        using var request = new HttpRequestMessage(method, address);
        if (body is byte[] bytes)
        {
            request.Content = new ByteArrayContent(bytes);
        }
        else if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<JsonElement> SendAndReadJson(HttpMethod method, string address, object? body)
    {
        using var response = await Send(method, address, body);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.IsSuccessStatusCode, $"{method} {address}: {(int)response.StatusCode} {json}");
        if (json == "")
        {
            return default;
        }

        return JsonDocument.Parse(json).RootElement;
    }
}
