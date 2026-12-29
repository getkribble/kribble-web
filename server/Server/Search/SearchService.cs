using Server.Accounts;
using Server.GitSync;
using Server.Shared;
using Server.Spaces;

namespace Server.Search;

public sealed class SearchService(
    SearchRepository searchRepository, GitConnectionRepository gitConnectionRepository, SpaceAccess spaceAccess)
{
    /// <summary>
    /// Searches one space or a <paramref name="folder"/> in it, or without <paramref name="slug"/>
    /// those of a team. Without a team, it searches all that the caller can read. With the hidden
    /// space of a git <paramref name="branch"/>, its pages replace those of the main branch.
    /// </summary>
    public async Task<List<SearchResult>> SearchAsync(
        Caller caller, string words, string? slug, string? folder = null, string? team = null, string? branch = null)
    {
        List<Space> spaces;
        if (slug is null)
        {
            spaces = await spaceAccess.GetSpacesAsync(caller, team);
        }
        else
        {
            var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);
            spaces = [space];
        }

        var spaceIds = spaces.Select(space => space.Id).ToList();
        var pathPrefix = string.IsNullOrEmpty(folder) ? "" : folder + "/";
        if (branch is null)
        {
            return await searchRepository.SearchAsync(spaceIds, pathPrefix, words, leftOutFolder: null);
        }

        var hiddenSpace = await spaceAccess.RequireRoleAsync(caller, branch, Role.Reader);
        var gitBranches = await gitConnectionRepository.GetBranchesInSpaceAsync(hiddenSpace.Id);
        if (hiddenSpace.ParentId is null || gitBranches.Count == 0)
        {
            throw new InvalidRequestException($"{branch} isn't a git branch.");
        }

        if (!spaceIds.Contains(hiddenSpace.ParentId.Value))
        {
            return await searchRepository.SearchAsync(spaceIds, pathPrefix, words, leftOutFolder: null);
        }

        spaceIds.Add(hiddenSpace.Id);
        var mainFolder = new LeftOutFolder(hiddenSpace.ParentId.Value, gitBranches[0].GetSpacePath(""));

        return await searchRepository.SearchAsync(spaceIds, pathPrefix, words, mainFolder);
    }
}
