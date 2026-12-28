using Microsoft.AspNetCore.Mvc;
using Server.Shared;
using Server.Spaces;

namespace Server.Home;

public sealed record HomeOverview(List<SpacePageCount> Spaces, List<RecentChange> Changes);

[Route("api/home")]
public sealed class HomeController(HomeRepository homeRepository, SpaceAccess spaceAccess) : ApiController
{
    /// <summary>For one team, or without <paramref name="team"/> for all spaces that the caller can read.</summary>
    [HttpGet]
    public async Task<HomeOverview> GetOverview(string? team)
    {
        var spaces = await spaceAccess.GetSpacesAsync(Caller, team);
        var spaceIds = spaces.Select(space => space.Id).ToArray();

        var pageCounts = await homeRepository.GetPageCountsAsync(spaceIds);
        var recentChanges = await homeRepository.GetRecentChangesAsync(spaceIds);

        return new HomeOverview(pageCounts, recentChanges);
    }
}
