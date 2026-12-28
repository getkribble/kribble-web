using Server.GitSync;
using Server.Notes;

namespace Server.Files;

/// <summary>
/// Every few hours, permanently deletes old trash, unused files, and git branches that weren't opened for a long time.
/// </summary>
public sealed class CleanupWorker(IServiceScopeFactory scopeFactory, FileStore fileStore, ILogger<CleanupWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    private static readonly TimeSpan TrashRetention = TimeSpan.FromDays(30);

    private static readonly TimeSpan UnusedBranchRetention = TimeSpan.FromDays(30);

    // A file is uploaded before the page that uses it is saved.
    private static readonly TimeSpan UnusedFileRetention = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CleanUpAsync(TrashRetention, UnusedFileRetention);
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Cleaning up failed; it will be tried again");
            }
        }
    }

    public async Task CleanUpAsync(TimeSpan trashRetention, TimeSpan unusedFileRetention)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var noteRepository = scope.ServiceProvider.GetRequiredService<NoteRepository>();
        var fileRepository = scope.ServiceProvider.GetRequiredService<FileRepository>();

        // Read before the database changes, so that files stored meanwhile count as new.
        var storedBefore = DateTime.UtcNow - unusedFileRetention;

        await scope.ServiceProvider.GetRequiredService<GitConnectionService>().CloseUnusedBranchesAsync(UnusedBranchRetention);
        await noteRepository.DeleteOldTrashAsync(trashRetention);
        await fileRepository.DeleteUnusedFilesAsync(unusedFileRetention);

        fileStore.DeleteUploadsBefore(storedBefore);
        foreach (var hash in fileStore.GetHashesStoredBefore(storedBefore))
        {
            var isUsed = await fileRepository.IsHashUsedAsync(hash);
            if (!isUsed)
            {
                fileStore.Delete(hash);
            }
        }
    }
}
