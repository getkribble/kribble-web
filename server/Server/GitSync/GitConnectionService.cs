using Server.Accounts;
using Server.Live;
using Server.Notes;
using Server.Publishing;
using Server.Shared;
using Server.Spaces;

namespace Server.GitSync;

/// <summary>
/// Space is the address of the space with the branch's pages. ConflictingPaths are the uncommitted
/// pages that git changed at the same lines. Both lists are empty for a branch in another space
/// than the requested one. IsSyncing is true while a fetch or commit is waiting or running.
/// </summary>
public sealed record BranchOverview(
    Guid Id, string Name, bool IsMain, bool IsReadOnly, string Space, string[] UncommittedPaths, string[] ConflictingPaths,
    SkippedFile[] SkippedFiles, string Error, DateTime? CheckedAt, bool IsSyncing);

public sealed record ConnectionOverview(
    Guid Id, string Folder, string Address, string RepositoryFolder, bool IsMainReadOnly, string CommitMessage,
    DateTime? WebhookReceivedAt, List<BranchOverview> Branches);

public sealed class GitConnectionService(
    GitConnectionRepository gitConnectionRepository,
    UncommittedPageRepository uncommittedPageRepository,
    NoteRepository noteRepository,
    SpaceRepository spaceRepository,
    SpaceAccess spaceAccess,
    SiteRepository siteRepository,
    GitHosts gitHosts,
    NoteChangePublisher noteChangePublisher,
    AuditLog auditLog,
    Database database)
{
    /// <summary>In events, for a page that was deleted.</summary>
    private const int DeletedVersion = 0;

    // ---- reading ----

    public async Task<List<ConnectionOverview>> GetConnectionsAsync(Caller caller, string slug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);
        await gitConnectionRepository.SetUsedAsync(space.Id);
        var branchesByConnection = (await gitConnectionRepository.GetBranchesOfAllConnectionsAsync(space.PermissionSpaceId))
            .ToLookup(branch => branch.ConnectionId);

        var overviews = new List<ConnectionOverview>();
        foreach (var connection in await gitConnectionRepository.GetConnectionsAsync(space.PermissionSpaceId))
        {
            var branches = new List<BranchOverview>();
            foreach (var branch in branchesByConnection[connection.Id])
            {
                var uncommittedPages = branch.SpaceId == space.Id ? await uncommittedPageRepository.GetPagesAsync(branch) : [];
                branches.Add(CreateOverview(branch, uncommittedPages));
            }

            overviews.Add(new ConnectionOverview(
                connection.Id, connection.Folder, connection.Address, connection.RepositoryFolder, connection.IsMainReadOnly,
                connection.CommitMessage, connection.WebhookReceivedAt, branches));
        }

        return overviews;
    }

    private static BranchOverview CreateOverview(GitBranch branch, List<UncommittedPage> uncommittedPages)
    {
        var uncommittedPaths = uncommittedPages.Select(page => page.NotePath ?? branch.GetSpacePath(page.SyncedPath!)).ToArray();
        var conflictingPaths = uncommittedPages.Where(page => page.HasConflict).Select(page => page.NotePath!).ToArray();

        return new BranchOverview(
            branch.Id, branch.Name, branch.IsMain, branch.IsReadOnly, branch.SpaceSlug, uncommittedPaths, conflictingPaths, branch.SkippedFiles,
            branch.Error, branch.CheckedAt, IsSyncing: branch.IsCommitDue || branch.FetchRequestedAt is not null);
    }

    /// <summary>
    /// The allowed beginnings of repository addresses for this space. Empty when the settings allow none.
    /// </summary>
    public async Task<string[]> GetAllowedAddressesAsync(Caller caller, string slug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Owner);

        return gitHosts.GetAddressesFor(space.Team);
    }

    /// <summary>Throws unless the branch belongs to this space and the caller has at least this role in it.</summary>
    public async Task<GitBranch> RequireBranchAsync(Caller caller, string slug, Guid branchId, Role minimumRole)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, minimumRole);
        var branch = await gitConnectionRepository.FindBranchAsync(branchId);
        var connection = branch is null ? null : await gitConnectionRepository.FindConnectionAsync(branch.ConnectionId);
        if (connection is null || connection.SpaceId != space.PermissionSpaceId)
        {
            throw new NotFoundException("This branch isn't open.");
        }

        return branch!;
    }

    private async Task<GitConnection> RequireConnectionAsync(Caller caller, string slug, Guid connectionId, Role minimumRole)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, minimumRole);
        var connection = await gitConnectionRepository.FindConnectionAsync(connectionId);

        return connection is not null && connection.SpaceId == space.PermissionSpaceId
            ? connection
            : throw new NotFoundException("This repository isn't connected.");
    }

    // ---- connections ----

    /// <summary>Connects a folder. The first fetch fills it, and restores pages from the trash that are also in git.</summary>
    public async Task ConnectAsync(Caller caller, string slug, ConnectRequest request)
    {
        caller.RequirePerson();
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Owner);
        space.RequireNotPersonal();
        if (space.ParentId is not null)
        {
            throw new InvalidRequestException("A git branch can't be connected to a repository.");
        }

        var cleanFolder = CheckFolder(request.Folder);
        var cleanRepositoryFolder = CheckFolder(request.RepositoryFolder);
        var cleanAddress = gitHosts.CheckAddress(request.Address, space.Team);
        var commitMessage = CommitMessageTemplate.Check(request.CommitMessage);
        await CheckFolderIsNotConnectedAsync(space, cleanFolder);
        var mainBranch = await ChooseMainBranchAsync(cleanAddress, space.Team, request.Branch.Trim());
        await CheckRepositoryFolderAsync(cleanAddress, space.Team, mainBranch, cleanRepositoryFolder);

        var connection = new GitConnection(
            Guid.CreateVersion7(), space.Id, space.Team, cleanFolder, cleanAddress, cleanRepositoryFolder, mainBranch, request.IsMainReadOnly,
            commitMessage, WebhookReceivedAt: null);
        await using var transaction = await database.BeginTransactionAsync();
        await noteRepository.LockSpaceForMoveAsync(space.Id);
        await ClearFolderAsync(caller, space, cleanFolder, request.IsReplacingPages);
        await gitConnectionRepository.AddConnectionAsync(connection);
        await gitConnectionRepository.AddBranchAsync(Guid.CreateVersion7(), connection.Id, mainBranch, space.Id);
        await transaction.CommitAsync();
        auditLog.Write(caller, $"connected the space {slug} to {cleanAddress}");
    }

    private static string CheckFolder(string folder)
    {
        var cleaned = folder.Trim().Trim('/');
        if (cleaned != "")
        {
            PagePath.CheckNames(cleaned);
        }

        return cleaned;
    }

    private async Task CheckFolderIsNotConnectedAsync(Space space, string folder)
    {
        foreach (var connection in await gitConnectionRepository.GetConnectionsAsync(space.Id))
        {
            if (IsSameOrInside(folder, connection.Folder) || IsSameOrInside(connection.Folder, folder))
            {
                var place = connection.Folder == "" ? "This space" : $"The folder {connection.Folder}";

                throw new ConflictException($"{place} is already connected to {connection.Address}.");
            }
        }
    }

    /// <summary>Moves the pages of a folder to the trash. Without permission, only the title page of a new folder.</summary>
    private async Task ClearFolderAsync(Caller caller, Space space, string folder, bool canDeletePages)
    {
        if (!canDeletePages)
        {
            await CheckHasOnlyTitlePageAsync(space, folder);
        }

        var notes = await noteRepository.GetNotesInFolderAsync(space.Id, folder);
        await noteRepository.MoveToTrashAsync(notes.Select(note => note.Id).ToArray(), caller.UserId);
        foreach (var note in notes)
        {
            await noteChangePublisher.PublishAsync(new NoteChangedEvent(space.Id, note.Path, DeletedVersion, caller.UserId));
        }
    }

    private async Task CheckHasOnlyTitlePageAsync(Space space, string folder)
    {
        var pathPrefix = folder == "" ? "" : folder + "/";
        var notes = await noteRepository.GetNotesAsync(space.Id);
        var hasOtherPages = notes.Exists(note =>
            note.Path.StartsWith(pathPrefix, StringComparison.Ordinal) && (note.Path != pathPrefix + "index.md" || !note.HasOnlyTitle));
        if (hasOtherPages)
        {
            throw new ConflictException("This folder already has pages. Connect an empty folder, then move the pages into it.");
        }
    }

    private static bool IsSameOrInside(string folder, string outerFolder)
    {
        return outerFolder == "" || $"{folder}/".StartsWith($"{outerFolder}/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Asks the git host, so that a wrong address or token is reported immediately.</summary>
    private async Task<string> ChooseMainBranchAsync(string address, string team, string branch)
    {
        try
        {
            var clone = await gitHosts.OpenCloneAsync(address, team);
            if (branch == "")
            {
                return await clone.GetDefaultBranchAsync();
            }

            BranchName.Check(branch);
            var branchNames = await clone.GetBranchNamesAsync();

            return branchNames.Contains(branch) ? branch : throw new InvalidRequestException(
                $"The repository has no branch {branch}. Leave the branch blank for the default one.");
        }
        catch (GitException exception)
        {
            throw new InvalidRequestException("The git host refused: " + exception.Message);
        }
    }

    /// <summary>Without the folder, the first fetch would fail after the pages were replaced.</summary>
    private async Task CheckRepositoryFolderAsync(string address, string team, string branch, string folder)
    {
        await using var repositoryLock = await gitConnectionRepository.TryLockRepositoryAsync(address);
        if (repositoryLock is null)
        {
            throw new ConflictException("This repository is being synced for another folder. Try again in a moment.");
        }

        try
        {
            var clone = await gitHosts.OpenCloneAsync(address, team);
            var commit = await clone.FetchBranchAsync(branch);
            if (commit is null || !await clone.HasFolderAsync(commit, folder))
            {
                throw new InvalidRequestException($"The branch {branch} has no folder {folder}.");
            }
        }
        catch (GitException exception)
        {
            throw new InvalidRequestException("The git host refused: " + exception.Message);
        }
    }

    /// <param name="isMainReadOnly">Whether pages can only be changed on other branches than the main one.</param>
    /// <param name="commitMessage">A <see cref="CommitMessageTemplate"/> for new commits.</param>
    public async Task ChangeSettingsAsync(Caller caller, string slug, Guid connectionId, bool isMainReadOnly, string commitMessage)
    {
        caller.RequirePerson();
        var connection = await RequireConnectionAsync(caller, slug, connectionId, Role.Owner);
        var cleanCommitMessage = CommitMessageTemplate.Check(commitMessage);
        if (isMainReadOnly && !connection.IsMainReadOnly)
        {
            await CheckHasNoWaitingPagesAsync(connection);
        }

        await gitConnectionRepository.ChangeSettingsAsync(connection.Id, isMainReadOnly, cleanCommitMessage);
    }

    /// <summary>Uncommitted pages could never be committed once the main branch is read-only.</summary>
    private async Task CheckHasNoWaitingPagesAsync(GitConnection connection)
    {
        var branches = await gitConnectionRepository.GetBranchesAsync(connection.Id);
        var uncommittedPages = await uncommittedPageRepository.GetPagesAsync(branches.Find(branch => branch.IsMain)!);
        if (uncommittedPages.Count > 0)
        {
            throw new ConflictException(
                $"{uncommittedPages[0].DisplayName} isn't in git yet. Wait for the next sync, or restore its last version from git in the history.");
        }
    }

    /// <summary>Ends a connection. Its pages stay in the space.</summary>
    public async Task DisconnectAsync(Caller caller, string slug, Guid connectionId)
    {
        caller.RequirePerson();
        var connection = await RequireConnectionAsync(caller, slug, connectionId, Role.Owner);
        foreach (var branch in await gitConnectionRepository.GetBranchesAsync(connection.Id))
        {
            await CheckHasNoSiteAsync(branch);
        }

        await gitConnectionRepository.DeleteConnectionAsync(connection.Id);
        auditLog.Write(caller, $"disconnected the space {slug} from {connection.Address}");
    }

    public async Task RequestFetchAsync(Caller caller, string slug, Guid branchId)
    {
        var branch = await RequireBranchAsync(caller, slug, branchId, Role.Reader);
        await gitConnectionRepository.RequestFetchAsync(branch.Id);
    }

    // ---- branches ----

    public async Task<List<string>> GetBranchNamesAsync(Caller caller, string slug, Guid connectionId)
    {
        var connection = await RequireConnectionAsync(caller, slug, connectionId, Role.Reader);
        try
        {
            var clone = await gitHosts.OpenCloneAsync(connection.Address, connection.Team);

            return await clone.GetBranchNamesAsync();
        }
        catch (GitException exception)
        {
            throw new InvalidRequestException(exception.Message);
        }
    }

    /// <summary>
    /// Opens a branch of the repository, and returns its id. A new branch starts at the
    /// last commit of the main branch.
    /// </summary>
    public async Task<Guid> OpenBranchAsync(Caller caller, string slug, Guid connectionId, string name, bool isNew)
    {
        var connection = await RequireConnectionAsync(caller, slug, connectionId, isNew ? Role.Writer : Role.Reader);
        BranchName.Check(name);
        var openBranches = await gitConnectionRepository.GetBranchesAsync(connection.Id);
        var openBranch = openBranches.Find(branch => branch.Name == name);
        if (openBranch is not null)
        {
            await gitConnectionRepository.SetUsedAsync(openBranch.SpaceId);

            return openBranch.Id;
        }

        try
        {
            var clone = await gitHosts.OpenCloneAsync(connection.Address, connection.Team);
            var hasBranch = (await clone.GetBranchNamesAsync()).Contains(name);
            if (hasBranch == isNew)
            {
                throw new ConflictException(isNew ? $"There is already a branch {name}." : $"The repository has no branch {name}.");
            }

            if (isNew)
            {
                caller.RequirePerson();
                await clone.PushAsync(openBranches.Find(branch => branch.IsMain)!.CommitHash, name);
            }
        }
        catch (GitException exception)
        {
            throw new InvalidRequestException(exception.Message);
        }

        return await AddBranchAsync(connection.Id, name);
    }

    /// <summary>Adds a hidden space for the pages of a branch. Returns the id of the branch.</summary>
    private async Task<Guid> AddBranchAsync(Guid connectionId, string name)
    {
        var connection = await gitConnectionRepository.FindConnectionAsync(connectionId);
        var branchId = Guid.CreateVersion7();
        var hiddenSpaceId = Guid.CreateVersion7();
        await using var transaction = await database.BeginTransactionAsync();
        await spaceRepository.AddHiddenSpaceAsync(hiddenSpaceId, HiddenSlug.Create(branchId), connection!.SpaceId);
        try
        {
            await gitConnectionRepository.AddBranchAsync(branchId, connectionId, name, hiddenSpaceId);
        }
        catch (DuplicateKeyException)
        {
            throw new ConflictException($"Someone just opened the branch {name}. Try again.");
        }

        await transaction.CommitAsync();

        return branchId;
    }

    /// <summary>Closes a branch in Kribble. The branch in git isn't deleted.</summary>
    public async Task CloseBranchAsync(Caller caller, string slug, Guid branchId)
    {
        caller.RequirePerson();
        var branch = await RequireBranchAsync(caller, slug, branchId, Role.Writer);
        if (branch.IsMain)
        {
            throw new InvalidRequestException("The main branch can't be closed. Disconnect the repository instead.");
        }

        await CheckHasNoSiteAsync(branch);
        await spaceRepository.DeleteSpaceAsync(branch.SpaceId);
    }

    private async Task CheckHasNoSiteAsync(GitBranch branch)
    {
        var sites = branch.IsMain ? [] : await siteRepository.GetSitesAsync(branch.SpaceId);
        if (sites.Count > 0)
        {
            throw new ConflictException($"The branch {branch.Name} has a site. Unpublish it first.");
        }
    }

    /// <summary>Closes branches that weren't opened for a long time, except those with uncommitted pages.</summary>
    public async Task CloseUnusedBranchesAsync(TimeSpan olderThan)
    {
        foreach (var branch in await gitConnectionRepository.GetUnusedBranchesAsync(olderThan))
        {
            var uncommittedPages = await uncommittedPageRepository.GetPagesAsync(branch);
            if (uncommittedPages.Count == 0)
            {
                await spaceRepository.DeleteSpaceAsync(branch.SpaceId);
            }
        }
    }
}
