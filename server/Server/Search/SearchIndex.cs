using Dapper;
using Microsoft.Extensions.Options;
using Npgsql;
using Server.Shared;

namespace Server.Search;

/// <summary>
/// Sets the languages of the search, which finds other forms of a word: "plugins" also
/// finds "plugin". Creates two database functions: search_words returns the words of a
/// page for notes.words, and search_query converts the entered text to a query.
/// </summary>
public sealed class SearchIndex(NpgsqlDataSource dataSource, IOptions<Settings> options, ILogger<SearchIndex> logger)
{
    private const string DefaultLanguage = "english";

    /// <summary>The number of characters of a page that are searched.</summary>
    private const int MaxLength = 500_000;

    /// <summary>
    /// The limit for a page with too many different words for Postgres, which stores at most 1 MB of them.
    /// </summary>
    private const int MaxLengthWithManyWords = 100_000;

    /// <summary>
    /// Creates the functions for the languages in the settings. After a change, all words are computed again.
    /// </summary>
    public async Task UpdateAsync()
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var languages = await GetLanguagesAsync(connection);

        // Blocks saves meanwhile, because they would use the old function. Reads are not blocked.
        await connection.ExecuteAsync("lock table notes in share row exclusive mode", transaction: transaction);

        const string functionSql = "select prosrc from pg_proc where oid = 'search_words(text, text)'::regprocedure";
        var oldFunction = await connection.QuerySingleAsync<string>(functionSql, transaction: transaction);
        await connection.ExecuteAsync(GetWordsFunction(languages), transaction: transaction);
        await connection.ExecuteAsync(GetQueryFunction(languages), transaction: transaction);
        var newFunction = await connection.QuerySingleAsync<string>(functionSql, transaction: transaction);

        if (newFunction != oldFunction)
        {
            logger.LogInformation("Updating the search index for {Languages}.", string.Join(", ", languages));

            // Postgres computes a generated column again when one of its source columns is set.
            await connection.ExecuteAsync("update notes set title = title", transaction: transaction, commandTimeout: 0);
        }

        await transaction.CommitAsync();
    }

    /// <summary>The names become part of the SQL, so only languages of Postgres are allowed.</summary>
    private async Task<List<string>> GetLanguagesAsync(NpgsqlConnection connection)
    {
        var languages = options.Value.SearchLanguages.Distinct().ToList();
        if (languages.Count == 0)
        {
            return [DefaultLanguage];
        }

        var knownLanguages = await connection.QueryAsync<string>(
            "select cfgname from pg_ts_config where cfgnamespace = 'pg_catalog'::regnamespace order by cfgname");
        var allowedLanguages = knownLanguages.ToList();
        foreach (var language in languages)
        {
            if (!allowedLanguages.Contains(language))
            {
                throw new InvalidOperationException(
                    $"{language} in SearchLanguages isn't a language that Postgres knows. It has {string.Join(", ", allowedLanguages)}.");
            }
        }

        return languages;
    }

    private static string GetWordsFunction(List<string> languages)
    {
        var wordForms = languages.Select(language =>
            $"""

                    || setweight(to_tsvector('{language}', title), 'A')
                    || to_tsvector('{language}', left(body, {MaxLength}))
            """);

        // "public." because a backup is restored without a search_path.
        return $"""
            create or replace function search_words(title text, body text) returns tsvector
                language plpgsql immutable strict
                as $$
            begin
                return setweight(to_tsvector('simple', public.plain(title)), 'A')
                    || to_tsvector('simple', public.plain(left(body, {MaxLength}))){string.Concat(wordForms)};
            exception when program_limit_exceeded then
                return setweight(to_tsvector('simple', public.plain(title)), 'A')
                    || to_tsvector('simple', public.plain(left(body, {MaxLengthWithManyWords})));
            end
            $$
            """;
    }

    private static string GetQueryFunction(List<string> languages)
    {
        var wordForms = languages.Select(language => $" || plainto_tsquery('{language}', words)");

        return $"""
            create or replace function search_query(words_as_typed text, words text) returns tsquery
                language sql stable strict parallel safe
                as $$ select to_tsquery('simple', public.plain(words_as_typed)){string.Concat(wordForms)} $$
            """;
    }
}
