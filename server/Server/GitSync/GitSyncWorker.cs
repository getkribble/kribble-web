using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// Commits saved pages, and fetches branches after a webhook or on request. Webhooks can
/// get lost, so each branch is also fetched after an hour without one.
/// </summary>
public sealed class GitSyncWorker(IServiceScopeFactory scopeFactory, GitHosts gitHosts, ILogger<GitSyncWorker> logger) : BackgroundService
{
    /// <summary>The first fetch of a large repository takes minutes, and must not block the others.</summary>
    private const int ParallelSyncs = 3;

    private const int MaxCommitAttempts = 3;

    /// <summary>How often the database is checked for work.</summary>
    private static readonly TimeSpan QueuePollInterval = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(1);

    private static readonly TimeSpan CommitRetryDelay = TimeSpan.FromMinutes(1);

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!gitHosts.AreThereAny)
        {
            return Task.CompletedTask;
        }

        return Task.WhenAll(Enumerable.Range(0, ParallelSyncs).Select(_ => SyncBranchesAsync(stoppingToken)));
    }

    private async Task SyncBranchesAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var hasSynced = false;
            try
            {
                hasSynced = await SyncNextBranchAsync();
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Looking for git branches to sync failed; trying again");
            }

            if (!hasSynced)
            {
                await Task.Delay(QueuePollInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Returns false when there is nothing to do, or other workers are doing it.</summary>
    private async Task<bool> SyncNextBranchAsync()
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var gitConnectionRepository = scope.ServiceProvider.GetRequiredService<GitConnectionRepository>();
        foreach (var branch in await gitConnectionRepository.GetBranchesToSyncAsync(MaxAge))
        {
            await using var repositoryLock = await gitConnectionRepository.TryLockRepositoryAsync(branch.Address);
            if (repositoryLock is null)
            {
                continue;
            }

            // Another worker may have synced it since the list was read.
            var waitingBranches = await gitConnectionRepository.GetBranchesToSyncAsync(MaxAge);
            var currentBranch = waitingBranches.Find(waiting => waiting.Id == branch.Id);
            if (currentBranch is null)
            {
                continue;
            }

            await SyncBranchAsync(currentBranch, scope.ServiceProvider);

            return true;
        }

        return false;
    }

    private async Task SyncBranchAsync(GitBranch branch, IServiceProvider services)
    {
        var gitConnectionRepository = services.GetRequiredService<GitConnectionRepository>();
        try
        {
            await FetchAndCommitAsync(branch, services);
        }
        catch (GitException exception)
        {
            await gitConnectionRepository.FailSyncAsync(branch, exception.Message, CommitRetryDelay);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Syncing {Branch} of {Repository} failed", branch.Name, branch.Address);
            await gitConnectionRepository.FailSyncAsync(
                branch, "Unexpected error. See the server log for details.", CommitRetryDelay);
        }
    }

    private static async Task FetchAndCommitAsync(GitBranch branch, IServiceProvider services)
    {
        var gitFetchService = services.GetRequiredService<GitFetchService>();
        var gitCommitService = services.GetRequiredService<GitCommitService>();

        // Without a new push, a commit needs no fetch before it.
        var isOnlyCommitDue = branch.IsCommitDue && branch.FetchRequestedAt is null && branch.CommitHash != "";
        if (isOnlyCommitDue && await gitCommitService.TryCommitAsync(branch))
        {
            return;
        }

        for (var attempt = 1; attempt <= MaxCommitAttempts; attempt++)
        {
            var fetchedBranch = await gitFetchService.FetchAsync(branch);
            if (await gitCommitService.TryCommitAsync(fetchedBranch))
            {
                return;
            }
        }

        throw new GitException("The branch keeps changing at the git host. Trying again in a minute.");
    }
}
