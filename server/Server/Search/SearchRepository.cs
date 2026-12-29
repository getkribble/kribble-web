using Server.Shared;

namespace Server.Search;

/// <summary>
/// Branch is the name of the page's git branch, or null for the main one. Snippet is a part of
/// the text, with <see cref="MatchStart"/> and <see cref="MatchEnd"/> around every matching word.
/// </summary>
public sealed record SearchResult(string Space, string SpaceName, string? Branch, string Path, string Title, string Snippet)
{
    // Control characters, because they don't occur in texts. The SQL below contains them too.
    public const string MatchStart = "\u0001";
    public const string MatchEnd = "\u0002";
}

/// <summary>
/// A folder that is excluded from the search. PathPrefix ends in a slash, or is empty for the whole space.
/// </summary>
public sealed record LeftOutFolder(Guid SpaceId, string PathPrefix);

/// <summary>
/// Full-text search in Postgres. Finds the words as typed, their other forms in the
/// languages of <see cref="SearchIndex"/>, and words that start with the last one. With
/// few results, pages with similar spellings are added.
/// </summary>
public sealed class SearchRepository(Database database)
{
    private const int MaxTerms = 20;
    private const int MaxResults = 30;

    /// <summary>With fewer results than this, similar spellings are searched too.</summary>
    private const int FewResults = 5;

    private const string IsSearched =
        """
        n.space_id = any(@spaceIds) and starts_with(n.path, @pathPrefix) and n.deleted_at is null
            and not (@leftOutSpaceId::uuid is not null and n.space_id = @leftOutSpaceId and starts_with(n.path, @leftOutPrefix))
        """;

    private const string BranchName = "case when s.parent_id is not null then (select name from git_branches where space_id = s.id) end";

    /// <summary>PathPrefix ends in a slash, or is empty for whole spaces.</summary>
    public async Task<List<SearchResult>> SearchAsync(
        List<Guid> spaceIds, string pathPrefix, string words, LeftOutFolder? leftOutFolder)
    {
        var terms = SplitIntoTerms(words);
        if (terms.Length == 0)
        {
            return [];
        }

        var results = await SearchWordsAsync(spaceIds, pathPrefix, terms, leftOutFolder);
        if (results.Count >= FewResults)
        {
            return results;
        }

        var foundPages = results.Select(result => (result.Space, result.Path)).ToHashSet();
        foreach (var similarResult in await SearchSimilarSpellingsAsync(spaceIds, pathPrefix, terms, leftOutFolder))
        {
            if (!foundPages.Contains((similarResult.Space, similarResult.Path)))
            {
                results.Add(similarResult);
            }
        }

        return results;
    }

    /// <summary>Keeps only letters and digits, so that a term can't contain Postgres operators.</summary>
    private static string[] SplitIntoTerms(string words)
    {
        var lettersAndSpaces = words.Select(character => char.IsLetter(character) || char.IsNumber(character) ? character : ' ');

        return string.Concat(lettersAndSpaces)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Take(MaxTerms)
            .ToArray();
    }

    private Task<List<SearchResult>> SearchWordsAsync(
        List<Guid> spaceIds, string pathPrefix, string[] terms, LeftOutFolder? leftOutFolder)
    {
        const string sql =
            $"""
            with query as (
                select search_query(@prefixQuery, @words) as q
            ), best as (
                select n.*, ts_rank(n.words, q) as rank, q from notes n, query
                where {IsSearched} and n.words @@ q
                order by rank desc, n.updated_at desc limit @MaxResults
            )
            select s.slug as Space, s.name as SpaceName, {BranchName} as Branch, b.path, b.title,
                ts_headline('shown', left(b.body, 100000), q, E'StartSel=\u0001, StopSel=\u0002, MaxWords=24, MinWords=10') as Snippet
            from best b join spaces s on s.id = b.space_id
            order by b.rank desc, b.updated_at desc
            """;

        // All words, with the last one as a prefix: "first & sec:*".
        var prefixQuery = string.Join(" & ", terms) + ":*";
        var words = string.Join(' ', terms);

        return database.QueryAsync<SearchResult>(sql, new
        {
            spaceIds, pathPrefix, prefixQuery, words, MaxResults, leftOutSpaceId = leftOutFolder?.SpaceId, leftOutPrefix = leftOutFolder?.PathPrefix,
        });
    }

    private Task<List<SearchResult>> SearchSimilarSpellingsAsync(
        List<Guid> spaceIds, string pathPrefix, string[] terms, LeftOutFolder? leftOutFolder)
    {
        const string sql =
            $"""
            select s.slug as Space, s.name as SpaceName, {BranchName} as Branch, n.path, n.title, left(n.body, 160) as Snippet
            from notes n join spaces s on s.id = n.space_id
            where {IsSearched}
                and (plain(@words) <% plain(n.title) or plain(@words) <% plain(left(n.body, 100000)))
            order by greatest(word_similarity(plain(@words), plain(n.title)), word_similarity(plain(@words), plain(left(n.body, 100000)))) desc
            limit 10
            """;
        var words = string.Join(' ', terms);

        return database.QueryAsync<SearchResult>(sql, new
        {
            spaceIds, pathPrefix, words, leftOutSpaceId = leftOutFolder?.SpaceId, leftOutPrefix = leftOutFolder?.PathPrefix,
        });
    }
}
