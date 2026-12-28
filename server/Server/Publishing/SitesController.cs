using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// Target is the name of a publish target, or empty for this server. An empty Generator means the default one.
/// </summary>
public sealed record AddSiteRequest(
    string Folder, string Slug, SiteSettings Settings, bool IsPublic,
    string Target = SiteTargets.ThisServer, string Generator = SiteGenerators.Default);

public sealed record UpdateSiteRequest(SiteSettings Settings, bool IsPublic, string Generator = SiteGenerators.Default);

[Route("api/spaces/{space}/sites")]
public sealed class SitesController(SiteService siteService, SiteGenerators siteGenerators) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> GetSites(string space)
    {
        var sites = await siteService.GetSitesAsync(Caller, space);
        var targetNames = await siteService.GetTargetNamesAsync(Caller, space);

        return Ok(new { siteGenerators.IsAvailable, Targets = targetNames, Generators = siteGenerators.Names, Sites = sites });
    }

    [HttpPost]
    public Task<Site> AddSite(string space, AddSiteRequest request)
    {
        return siteService.AddSiteAsync(Caller, space, request);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> UpdateSite(string space, Guid id, UpdateSiteRequest request)
    {
        await siteService.UpdateSiteAsync(Caller, space, id, request);

        return NoContent();
    }

    [HttpPost("{id:guid}/build")]
    public async Task<IActionResult> QueueBuild(string space, Guid id)
    {
        await siteService.QueueBuildAsync(Caller, space, id);

        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteSite(string space, Guid id)
    {
        await siteService.DeleteSiteAsync(Caller, space, id);

        return NoContent();
    }
}
