using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.ShareLinks;

/// <summary>Path is empty for the whole space. Without Hours the link never expires.</summary>
public sealed record AddShareLinkRequest(string Path, int? Hours = null);

[Route("api/spaces/{space}/share-links")]
public sealed class ShareLinksController(ShareLinkService shareLinkService) : ApiController
{
    [HttpGet]
    public Task<List<ShareLinkOverview>> GetLinks(string space)
    {
        return shareLinkService.GetLinksAsync(Caller, space);
    }

    [HttpPost]
    public Task<ShareLinkOverview> AddLink(string space, AddShareLinkRequest request)
    {
        return shareLinkService.AddLinkAsync(Caller, space, request.Path, request.Hours);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteLink(string space, Guid id)
    {
        await shareLinkService.DeleteLinkAsync(Caller, space, id);

        return NoContent();
    }
}
