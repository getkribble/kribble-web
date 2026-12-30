using Server.Accounts;
using Server.Shared;
using Server.Spaces;

namespace Server.Publishing;

/// <summary>
/// Adds, changes and deletes sites. A site can make pages public, so only owners of the
/// space can manage it, and no access tokens.
/// </summary>
public sealed class SiteService(
    SiteRepository siteRepository, SiteTargets siteTargets, SiteGenerators siteGenerators, SpaceAccess spaceAccess,
    SpaceRepository spaceRepository, AuditLog auditLog)
{
    private const int MaxTitleLength = 100;

    private const string PlainHeadingFont = "sans";

    public async Task<List<Site>> GetSitesAsync(Caller caller, string spaceSlug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, spaceSlug, Role.Writer);
        var sites = await siteRepository.GetSitesAsync(space.Id);
        var changeCounts = await siteRepository.CountUnpublishedChangesAsync(space.Id);
        var changesBySite = changeCounts.ToDictionary(count => count.SiteId, count => count.Changes);

        return sites.ConvertAll(site => site with { UnpublishedChanges = changesBySite.GetValueOrDefault(site.Id) });
    }

    public async Task<List<string>> GetTargetNamesAsync(Caller caller, string spaceSlug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, spaceSlug, Role.Writer);

        return GetTargetNames(space);
    }

    /// <summary>The settings name ordinary spaces. A git branch can publish to the same targets as its space.</summary>
    private List<string> GetTargetNames(Space space)
    {
        return siteTargets.GetNamesForSpace(space.Parent ?? space.Slug);
    }

    public async Task<Site> AddSiteAsync(Caller caller, string spaceSlug, AddSiteRequest request)
    {
        var space = await RequireOwnerAsync(caller, spaceSlug);
        space.RequireNotPersonal();
        if (!Slug.IsValid(request.Slug))
        {
            throw new InvalidRequestException("The address of a site can only have lowercase letters, numbers and dashes.");
        }

        if (request.Folder != "")
        {
            PagePath.CheckNames(request.Folder);
        }

        if (request.Target != SiteTargets.ThisServer && !GetTargetNames(space).Contains(request.Target))
        {
            throw new InvalidRequestException($"This space can't publish to {request.Target}.");
        }

        CheckGenerator(request.Generator);
        CheckSettings(request.Settings, request.Target, request.IsPublic);

        var id = Guid.CreateVersion7();
        try
        {
            await siteRepository.AddSiteAsync(id, space.Id, request);
        }
        catch (DuplicateKeyException)
        {
            throw new ConflictException("There is already a site at this address.");
        }

        await siteRepository.QueueBuildAsync(id);
        auditLog.Write(caller, $"published the space {spaceSlug} as the {GetVisibility(request.IsPublic)} site {request.Slug}");
        var site = await siteRepository.FindSiteAsync(space.Id, id);

        return site!;
    }

    public async Task UpdateSiteAsync(Caller caller, string spaceSlug, Guid id, UpdateSiteRequest request)
    {
        var site = await GetSiteAsOwnerAsync(caller, spaceSlug, id);
        CheckGenerator(request.Generator);
        CheckSettings(request.Settings, site.Target, request.IsPublic);
        await siteRepository.UpdateSiteAsync(site.Id, request);
        await siteRepository.QueueBuildAsync(site.Id);
        if (request.IsPublic != site.IsPublic)
        {
            auditLog.Write(caller, $"made the site {site.Slug} {GetVisibility(request.IsPublic)}");
        }
    }

    public async Task QueueBuildAsync(Caller caller, string spaceSlug, Guid id)
    {
        var site = await GetSiteAsOwnerAsync(caller, spaceSlug, id);
        await siteRepository.QueueBuildAsync(site.Id);
    }

    public async Task DeleteSiteAsync(Caller caller, string spaceSlug, Guid id)
    {
        var site = await GetSiteAsOwnerAsync(caller, spaceSlug, id);
        await UnpublishAndDeleteAsync(site);
        auditLog.Write(caller, $"unpublished the site {site.Slug}");
    }

    private static string GetVisibility(bool isPublic)
    {
        return isPublic ? "public" : "private";
    }

    /// <summary>Has to be called before the space is deleted. The calling method has to check the rights.</summary>
    public async Task DeleteSitesOfSpaceAsync(Guid spaceId)
    {
        foreach (var site in await siteRepository.GetSitesAsync(spaceId))
        {
            await UnpublishAndDeleteAsync(site);
        }
    }

    private async Task UnpublishAndDeleteAsync(Site site)
    {
        var wasCancelled = await siteRepository.TryCancelBuildAsync(site.Id);
        if (!wasCancelled)
        {
            throw new ConflictException($"{site.Settings.Title} is being built right now. Try again in a minute.");
        }

        // A target that was removed from the settings can't be reached, but the site must still be deletable.
        var target = siteTargets.FindTarget(site.Target);
        if (target is not null)
        {
            try
            {
                await target.UnpublishAsync(site, CancellationToken.None);
            }
            catch (Exception exception) when (site.Target != SiteTargets.ThisServer)
            {
                throw new ConflictException($"{site.Settings.Title} is still at {site.Target}: {exception.Message}");
            }
        }

        await siteRepository.DeleteSiteAsync(site.Id);
    }

    /// <summary>Returns a site if the caller can see it: a public one, or one whose space they can read.</summary>
    public async Task<Site> GetSiteForVisitorAsync(Caller? caller, string siteSlug)
    {
        var site = await siteRepository.FindSiteBySlugAsync(siteSlug);
        var isVisible = site is not null && await IsVisibleAsync(site, caller);
        if (!isVisible)
        {
            throw new NotFoundException("Site not found. You may have to sign in to see it.");
        }

        return site!;
    }

    private async Task<bool> IsVisibleAsync(Site site, Caller? caller)
    {
        if (site.IsPublic)
        {
            return true;
        }

        var isPerson = caller is not null && caller.TokenName is null;

        return isPerson && await spaceRepository.CanReadAsync(site.SpaceId, caller!.UserId);
    }

    private Task<Space> RequireOwnerAsync(Caller caller, string spaceSlug)
    {
        caller.RequirePerson();

        return spaceAccess.RequireRoleAsync(caller, spaceSlug, Role.Owner);
    }

    private async Task<Site> GetSiteAsOwnerAsync(Caller caller, string spaceSlug, Guid id)
    {
        var space = await RequireOwnerAsync(caller, spaceSlug);
        var site = await siteRepository.FindSiteAsync(space.Id, id);

        return site ?? throw new NotFoundException("There is no such site.");
    }

    private void CheckGenerator(string name)
    {
        if (name != SiteGenerators.Default && siteGenerators.FindGenerator(name) is null)
        {
            throw new InvalidRequestException($"This server has no generator with the name {name}.");
        }
    }

    private static void CheckSettings(SiteSettings settings, string target, bool isPublic)
    {
        // Only this server can check who is signed in, so other targets need public sites.
        if (target != SiteTargets.ThisServer && !isPublic)
        {
            throw new InvalidRequestException($"Sites at {target} are public. Set the visibility to public, or publish it on this server.");
        }

        if (settings.Title.Trim().Length is 0 or > MaxTitleLength)
        {
            throw new InvalidRequestException($"Enter a title with at most {MaxTitleLength} characters.");
        }

        if (settings.HeadingFont is not (null or "" or PlainHeadingFont))
        {
            throw new InvalidRequestException($"Headings have the font \"{PlainHeadingFont}\", or none for the usual one.");
        }

        CheckPicture(settings.Logo);
        SiteColours.Check(settings);
        foreach (var item in settings.Nav ?? [])
        {
            CheckNavItem(item);
        }

        foreach (var link in settings.SocialLinks ?? [])
        {
            CheckWebAddress(link);
        }

        if (settings.Landing is not null)
        {
            CheckLanding(settings.Landing);
        }
    }

    private static void CheckLanding(LandingPage landing)
    {
        CheckPicture(landing.Picture);
        foreach (var button in landing.Buttons ?? [])
        {
            CheckNavItem(button);
        }

        foreach (var card in landing.Cards ?? [])
        {
            CheckNavItem(new NavItem(card.Text, card.Link, card.Folder));
            CheckPicture(card.Picture);
        }
    }

    private static void CheckPicture(string? path)
    {
        if (!string.IsNullOrEmpty(path))
        {
            PagePath.CheckFile(path);
        }
    }

    private static void CheckNavItem(NavItem item)
    {
        var isFolder = !string.IsNullOrEmpty(item.Folder);
        if (isFolder)
        {
            PagePath.CheckNames(item.Folder!);
            return;
        }

        if (string.IsNullOrWhiteSpace(item.Text))
        {
            throw new InvalidRequestException("Every link in the menu needs a text.");
        }

        var link = item.Link ?? "";
        var isInSite = link.StartsWith('/');
        if (!isInSite)
        {
            CheckWebAddress(link);
        }
    }

    /// <summary>Allows only http and https, because links such as javascript: could run a script.</summary>
    private static void CheckWebAddress(string address)
    {
        var isUrl = Uri.TryCreate(address, UriKind.Absolute, out var url);
        if (!isUrl || (url!.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
        {
            throw new InvalidRequestException($"\"{address}\" isn't an address of a website, such as https://example.com.");
        }
    }
}
