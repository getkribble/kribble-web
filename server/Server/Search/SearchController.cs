using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Search;

[Route("api/search")]
public sealed class SearchController(SearchService searchService) : ApiController
{
    /// <summary>
    /// Searches one space or a folder in it, the spaces of one team, or all that the caller can read. Branch is
    /// the address of a git branch's hidden space, whose pages then replace those of the main branch.
    /// </summary>
    [HttpGet]
    public Task<List<SearchResult>> Search(string? words, string? space, string? folder, string? team, string? branch)
    {
        return searchService.SearchAsync(Caller, words ?? "", space, folder, team, branch);
    }
}
