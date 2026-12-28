using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// Receives push webhooks. GitHub and Gitea send the same format: a JSON body, and a
/// signature made with the secret in the settings.
/// </summary>
[Route("api/git/webhook")]
public sealed class GitWebhookController(GitHosts gitHosts, GitConnectionRepository gitConnectionRepository) : ApiController
{
    private const int MaxBodySize = 25 * 1024 * 1024;
    private const string BranchPrefix = "refs/heads/";

    /// <summary>After is the newest commit. The changes themselves are fetched from the git host.</summary>
    private sealed record PushPayload(string? Ref, string? After, PushedRepository? Repository);

    private sealed record PushedRepository(string? CloneUrl);

    private static readonly JsonSerializerOptions PayloadOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    [AllowAnonymous]
    [HttpPost]
    [RequestSizeLimit(MaxBodySize)]
    public async Task<IActionResult> Receive([FromHeader(Name = "X-Hub-Signature-256")] string? signature)
    {
        if (!gitHosts.AcceptWebhooks)
        {
            throw new UnauthorizedException("This server has no webhook secret in its settings.");
        }

        var body = new MemoryStream();
        await Request.Body.CopyToAsync(body);
        var senders = gitHosts.GetSendersOfWebhook(body.ToArray(), signature ?? "");
        if (senders.Count == 0)
        {
            throw new UnauthorizedException("The signature is wrong. Check the secret of the webhook.");
        }

        var payload = ReadPayload(body.ToArray());
        var address = GitHostSettings.CleanAddress(payload.Repository?.CloneUrl ?? "");

        // The secret of one git host must not allow webhooks for another.
        var isAboutTheirRepository = senders.Any(host => host.Contains(address));
        if (!isAboutTheirRepository)
        {
            return NoContent();
        }

        await gitConnectionRepository.SetWebhookReceivedAsync(address);
        if (payload.Ref is not null && payload.Ref.StartsWith(BranchPrefix, StringComparison.Ordinal))
        {
            await gitConnectionRepository.RequestFetchAsync(address, payload.Ref[BranchPrefix.Length..], payload.After);
        }

        return NoContent();
    }

    private static PushPayload ReadPayload(byte[] body)
    {
        try
        {
            return JsonSerializer.Deserialize<PushPayload>(body, PayloadOptions)!;
        }
        catch (JsonException)
        {
            throw new InvalidRequestException("Set the content type of the webhook to application/json.");
        }
    }
}
