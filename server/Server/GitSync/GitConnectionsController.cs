using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// Folder is in the space, and RepositoryFolder in the repository; "" means all of it.
/// Without a Branch, the default branch is used. IsMainReadOnly is for a main branch that
/// the git host protects. CommitMessage is a <see cref="CommitMessageTemplate"/>.
/// </summary>
/// <summary>IsReplacingPages moves the pages that are in the folder to the trash.</summary>
public sealed record ConnectRequest(
    string Folder, string Address, string RepositoryFolder = "", string Branch = "", bool IsMainReadOnly = false,
    string CommitMessage = "", bool IsReplacingPages = false);

public sealed record ConnectionSettingsRequest(bool IsMainReadOnly, string CommitMessage = "");

public sealed record OpenBranchRequest(string Name, bool IsNew = false);

public sealed record ResolveConflictRequest(string Path, string Text, int BaseVersion);

[Route("api/spaces/{space}/git")]
public sealed class GitConnectionsController(GitConnectionService gitConnectionService, GitConflictService gitConflictService) : ApiController
{
    [HttpGet]
    public Task<List<ConnectionOverview>> GetConnections(string space)
    {
        return gitConnectionService.GetConnectionsAsync(Caller, space);
    }

    [HttpGet("allowed-addresses")]
    public Task<string[]> GetAllowedAddresses(string space)
    {
        return gitConnectionService.GetAllowedAddressesAsync(Caller, space);
    }

    [HttpPost]
    public async Task<IActionResult> Connect(string space, ConnectRequest request)
    {
        await gitConnectionService.ConnectAsync(Caller, space, request);

        return NoContent();
    }

    [HttpPut("{connection:guid}")]
    public async Task<IActionResult> ChangeSettings(string space, Guid connection, ConnectionSettingsRequest request)
    {
        await gitConnectionService.ChangeSettingsAsync(Caller, space, connection, request.IsMainReadOnly, request.CommitMessage);

        return NoContent();
    }

    [HttpDelete("{connection:guid}")]
    public async Task<IActionResult> Disconnect(string space, Guid connection)
    {
        await gitConnectionService.DisconnectAsync(Caller, space, connection);

        return NoContent();
    }

    // ---- branches ----

    [HttpGet("{connection:guid}/branch-names")]
    public Task<List<string>> GetBranchNames(string space, Guid connection)
    {
        return gitConnectionService.GetBranchNamesAsync(Caller, space, connection);
    }

    [HttpPost("{connection:guid}/branches")]
    public async Task<IActionResult> OpenBranch(string space, Guid connection, OpenBranchRequest request)
    {
        var id = await gitConnectionService.OpenBranchAsync(Caller, space, connection, request.Name, request.IsNew);

        return Ok(new { Id = id });
    }

    [HttpDelete("branches/{branch:guid}")]
    public async Task<IActionResult> CloseBranch(string space, Guid branch)
    {
        await gitConnectionService.CloseBranchAsync(Caller, space, branch);

        return NoContent();
    }

    [HttpPost("branches/{branch:guid}/fetch")]
    public async Task<IActionResult> Fetch(string space, Guid branch)
    {
        await gitConnectionService.RequestFetchAsync(Caller, space, branch);

        return NoContent();
    }

    // ---- conflicts ----

    [HttpGet("branches/{branch:guid}/conflicts/{**path}")]
    public Task<PageConflict> GetConflict(string space, Guid branch, string path)
    {
        return gitConflictService.GetConflictAsync(Caller, space, branch, path);
    }

    [HttpPost("branches/{branch:guid}/resolve")]
    public async Task<IActionResult> ResolveConflict(string space, Guid branch, ResolveConflictRequest request)
    {
        await gitConflictService.ResolveConflictAsync(Caller, space, branch, request.Path, request.Text, request.BaseVersion);

        return NoContent();
    }
}
