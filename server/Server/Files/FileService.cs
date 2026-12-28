using Server.Accounts;
using Server.GitSync;
using Server.Shared;
using Server.Spaces;

namespace Server.Files;

public sealed class FileService(
    FileRepository fileRepository, FileStore fileStore, SpaceAccess spaceAccess, GitBranchRules gitBranchRules)
{
    public async Task<List<StoredFile>> GetFilesAsync(Caller caller, string slug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);

        return await fileRepository.GetFilesAsync(space.Id);
    }

    public async Task<StoredFile> GetFileAsync(Caller caller, string slug, string path)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);
        var file = await fileRepository.FindFileAsync(space.Id, path);

        return file ?? throw new NotFoundException($"There is no file at {path}.");
    }

    public Stream OpenContent(StoredFile file)
    {
        return fileStore.Open(file.Hash);
    }

    /// <summary>
    /// Never replaces a file: a second quests.png becomes quests-2.png. Returns the file
    /// with its final path, or the existing file when its contents are the same.
    /// </summary>
    public async Task<StoredFile> AddFileAsync(Caller caller, string slug, string path, Stream content, CancellationToken cancellationToken)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
        PagePath.CheckFile(path);
        await gitBranchRules.CheckCanChangeAsync(space, path);
        var storedContent = await fileStore.SaveAsync(content, cancellationToken);

        for (var number = 1; ; number++)
        {
            var numberedPath = number == 1 ? path : AddNumber(path, number);
            var file = new StoredFile(numberedPath, storedContent.Hash, storedContent.Size);
            var wasAdded = await fileRepository.TryAddFileAsync(space.Id, file, caller.UserId);
            if (wasAdded)
            {
                return file;
            }

            var existingFile = await fileRepository.FindFileAsync(space.Id, file.Path);
            if (existingFile is not null && existingFile.Hash == file.Hash)
            {
                return existingFile;
            }
        }
    }

    /// <summary>Puts a file at exactly this path, and replaces an existing one.</summary>
    public async Task<StoredFile> AddOrReplaceFileAsync(
        Caller caller, string slug, string path, Stream content, CancellationToken cancellationToken)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Writer);
        PagePath.CheckFile(path);
        await gitBranchRules.CheckCanChangeAsync(space, path);

        var storedContent = await fileStore.SaveAsync(content, cancellationToken);
        var file = new StoredFile(path, storedContent.Hash, storedContent.Size);
        await fileRepository.AddOrReplaceFileAsync(space.Id, file, caller.UserId);

        return file;
    }

    /// <summary>_assets/quests.png becomes _assets/quests-2.png.</summary>
    private static string AddNumber(string path, int number)
    {
        var extension = Path.GetExtension(path);
        var pathWithoutExtension = path[..^extension.Length];

        return $"{pathWithoutExtension}-{number}{extension}";
    }
}
