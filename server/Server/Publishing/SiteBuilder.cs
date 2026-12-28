using Microsoft.Extensions.Options;
using Server.Shared;
using Server.Spaces;

namespace Server.Publishing;

/// <summary>
/// Builds the queued sites, one at a time: <see cref="SiteSource"/> writes the pages into a folder,
/// the engine converts them to content, the generator makes a website, and the target publishes it.
/// </summary>
public sealed class SiteBuilder(
    IServiceScopeFactory scopeFactory,
    Engine engine,
    SiteGenerators siteGenerators,
    SiteTargets siteTargets,
    IOptions<Settings> settings,
    ILogger<SiteBuilder> logger) : BackgroundService
{
    private static readonly TimeSpan QueuePollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (siteGenerators.IsAvailable && !stoppingToken.IsCancellationRequested)
        {
            try
            {
                var hasBuilt = await BuildNextSiteAsync(stoppingToken);
                if (!hasBuilt)
                {
                    await Task.Delay(QueuePollInterval, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Building sites failed; trying again");
                await Task.Delay(QueuePollInterval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Returns false when the queue is empty.</summary>
    private async Task<bool> BuildNextSiteAsync(CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var siteRepository = scope.ServiceProvider.GetRequiredService<SiteRepository>();
        var site = await siteRepository.TakeNextFromQueueAsync();
        if (site is null)
        {
            return false;
        }

        var workFolder = Path.Combine(Path.GetFullPath(settings.Value.Data), "builds", site.Id.ToString());
        try
        {
            await BuildAndPublishAsync(site, workFolder, scope.ServiceProvider, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await siteRepository.ReturnToQueueAsync(site.Id);
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Building the site {Site} failed", site.Slug);
            await siteRepository.FailBuildAsync(site.Id, exception.Message);
        }
        finally
        {
            DeleteFolder(workFolder);
        }

        return true;
    }

    private async Task BuildAndPublishAsync(Site site, string workFolder, IServiceProvider services, CancellationToken stoppingToken)
    {
        // The settings may have changed since the site was added.
        var spaceSlug = await services.GetRequiredService<SpaceRepository>().FindSlugInSettingsAsync(site.SpaceId);
        var isAllowed = site.Target == SiteTargets.ThisServer || siteTargets.GetNamesForSpace(spaceSlug!).Contains(site.Target);
        var target = siteTargets.FindTarget(site.Target);
        if (target is null || !isAllowed)
        {
            throw new InvalidRequestException(
                $"This space can no longer publish to {site.Target}. Unpublish the site and publish it again.");
        }

        var generator = siteGenerators.FindGenerator(site.Generator);
        if (generator is null)
        {
            throw new InvalidRequestException(
                $"The generator {site.Generator} is no longer configured. Edit the site to choose another one.");
        }

        // An interrupted build may have left files.
        DeleteFolder(workFolder);

        var address = await target.GetAddressAsync(site, stoppingToken);
        var sourceFolder = Path.Combine(workFolder, "source");
        await services.GetRequiredService<SiteSource>().WriteAsync(site, address, sourceFolder);

        var contentFolder = Path.Combine(workFolder, "content");
        await engine.PrepareSiteAsync(sourceFolder, contentFolder);
        var finishedFolder = Path.Combine(workFolder, "finished");
        var log = await generator.GenerateAsync(contentFolder, finishedFolder, stoppingToken);
        await target.PublishAsync(site, finishedFolder, stoppingToken);
        await services.GetRequiredService<SiteRepository>().FinishBuildAsync(site.Id, site.Build + 1, address, log);
    }

    private static void DeleteFolder(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
