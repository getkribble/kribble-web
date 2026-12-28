using System.Text.Json;
using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// A folder of a space that is synced with a folder of a git repository. When the main
/// branch is read-only, pages can only be changed on other branches. CommitMessage is a
/// <see cref="CommitMessageTemplate"/>. Team is the address of the team that has the space.
/// </summary>
public sealed record GitConnection(
    Guid Id, Guid SpaceId, string Team, string Folder, string Address, string RepositoryFolder, string MainBranch, bool IsMainReadOnly,
    string CommitMessage, DateTime? WebhookReceivedAt);

/// <summary>A file of a repository that can't be in the space. Reason is shown to users.</summary>
public sealed record SkippedFile(string Path, string Reason);

/// <summary>
/// A branch with the properties of its connection. The pages of the main branch are in the space itself,
/// and those of each other branch in a hidden space. CommitDueAt is null when everything is committed.
/// </summary>
public sealed record GitBranch(
    Guid Id,
    Guid ConnectionId,
    Guid SpaceId,
    string SpaceSlug,
    string Team,
    string Name,
    string MainBranch,
    bool IsMainReadOnly,
    string CommitMessage,
    string Address,
    string Folder,
    string RepositoryFolder,
    string CommitHash,
    string SkippedFilesJson,
    string Error,
    DateTime? FetchRequestedAt,
    DateTime? CommitDueAt,
    bool IsCommitDue,
    DateTime? CheckedAt)
{
    public bool IsMain => Name == MainBranch;

    public bool IsReadOnly => IsMain && IsMainReadOnly;

    public SkippedFile[] SkippedFiles => JsonSerializer.Deserialize<SkippedFile[]>(SkippedFilesJson, JsonSerializerOptions.Web)!;

    /// <summary>The path in the space for a path in the connected folder.</summary>
    public string GetSpacePath(string path)
    {
        return Folder == "" ? path : $"{Folder}/{path}";
    }

    /// <summary>The path in the repository for a path in the connected folder.</summary>
    public string GetRepositoryPath(string path)
    {
        return RepositoryFolder == "" ? path : $"{RepositoryFolder}/{path}";
    }

    /// <summary>
    /// The path in the connected folder for a path in the space. Null when it is outside of the folder.
    /// </summary>
    public string? FindPathInFolder(string spacePath)
    {
        if (Folder == "")
        {
            return spacePath;
        }

        return spacePath.StartsWith(Folder + "/", StringComparison.Ordinal) ? spacePath[(Folder.Length + 1)..] : null;
    }
}

/// <summary>
/// A file in the last synced commit of a branch. A page has a note, and any other file a FileHash.
/// NoteVersion is the version with the same text as in the commit, or 0 when there is none.
/// </summary>
public sealed record SyncedFile(
    string Path, string BlobHash, Guid? NoteId, int NoteVersion, string FileHash = "", string? ConflictingBlobHash = null)
{
    public bool IsPage => PagePath.IsPage(Path);
}
