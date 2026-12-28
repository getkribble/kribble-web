using Dapper;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Server.Search;
using Server.Shared;

namespace Server.Tests;

public sealed class SearchIndexTests(PostgresFixture postgres)
{
    [Fact]
    public async Task Finds_word_forms_of_the_languages_in_the_settings()
    {
        await using var dataSource = NpgsqlDataSource.Create(await postgres.CreateDatabase());
        await AddPage(dataSource, "Der Vertrag und le cheval, with plugins.");

        await UpdateIndex(dataSource);
        Assert.True(await Finds(dataSource, "plugin"));
        Assert.True(await Finds(dataSource, "vertrag"));
        Assert.False(await Finds(dataSource, "Verträge"));

        await UpdateIndex(dataSource, "german", "french");
        Assert.True(await Finds(dataSource, "Verträge"));
        Assert.True(await Finds(dataSource, "chevaux"));
        Assert.False(await Finds(dataSource, "plugged"));

        await UpdateIndex(dataSource, "english");
        Assert.True(await Finds(dataSource, "plugin"));
        Assert.False(await Finds(dataSource, "Verträge"));
    }

    [Fact]
    public async Task Changes_no_page_when_the_languages_are_the_same()
    {
        await using var dataSource = NpgsqlDataSource.Create(await postgres.CreateDatabase());
        await AddPage(dataSource, "Some text.");
        await UpdateIndex(dataSource, "english", "hungarian");
        var rowVersion = await GetRowVersion(dataSource);

        await UpdateIndex(dataSource, "english", "hungarian");
        Assert.Equal(rowVersion, await GetRowVersion(dataSource));

        await UpdateIndex(dataSource, "hungarian");
        Assert.NotEqual(rowVersion, await GetRowVersion(dataSource));
    }

    [Theory]
    [InlineData("hungarain")]
    [InlineData("english', title); drop table notes; --")]
    public async Task Refuses_a_language_that_Postgres_does_not_know(string language)
    {
        await using var dataSource = NpgsqlDataSource.Create(await postgres.CreateDatabase());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => UpdateIndex(dataSource, "english", language));
        Assert.Contains(language, exception.Message);
        Assert.Contains("hungarian, indonesian", exception.Message);
    }

    [Fact]
    public async Task Takes_a_page_with_more_words_than_Postgres_can_index()
    {
        await using var dataSource = NpgsqlDataSource.Create(await postgres.CreateDatabase());
        await UpdateIndex(dataSource, "english", "hungarian", "german");

        // The second half would be found if Postgres had indexed all of the words.
        await AddPage(dataSource, $"Firstword {CreateWords(15_000)} middleword {CreateWords(30_000)}");

        Assert.True(await Finds(dataSource, "firstword"));
        Assert.True(await Finds(dataSource, "quests"));
        Assert.False(await Finds(dataSource, "middleword"));

        // The words of the page are computed again, which must not stop the server from starting.
        await UpdateIndex(dataSource, "german");
        Assert.True(await Finds(dataSource, "firstword"));
    }

    [Fact]
    public async Task Works_with_every_language_that_the_example_of_the_settings_names()
    {
        await using var dataSource = NpgsqlDataSource.Create(await postgres.CreateDatabase());
        var example = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "appsettings.example.json"), TestContext.Current.CancellationToken);
        var names = example.Split("// Possible:")[1].Split(". \"simple\"")[0];
        var languages = names.Replace("//", "").Split(',', StringSplitOptions.TrimEntries);

        await UpdateIndex(dataSource, [.. languages, "simple"]);
        Assert.Equal(28, languages.Length);
    }

    /// <summary>Each word is different, and has an ending that only some languages remove.</summary>
    private static string CreateWords(int count)
    {
        const string letters = "abcdefghijklmnopqrstuvwxyz";
        string[] endings = ["ings", "ations", "eknek"];
        var random = new Random(count);
        var words = Enumerable.Range(0, count).Select(number => new string(random.GetItems<char>(letters, 8)) + endings[number % 3]);

        return string.Join(' ', words);
    }

    private static Task UpdateIndex(NpgsqlDataSource dataSource, params string[] languages)
    {
        var options = Options.Create(new Settings { SearchLanguages = languages });

        return new SearchIndex(dataSource, options, NullLogger<SearchIndex>.Instance).UpdateAsync();
    }

    private static async Task AddPage(NpgsqlDataSource dataSource, string body)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            """
            insert into spaces (id, slug, name, team_id) select gen_random_uuid(), 'docs', 'Docs', id from teams;
            insert into notes (id, space_id, path, text, title, body, version)
            select gen_random_uuid(), id, 'a.md', '', 'Quests', @body, 1 from spaces;
            """,
            new { body });
    }

    private static async Task<bool> Finds(NpgsqlDataSource dataSource, string word)
    {
        await using var connection = await dataSource.OpenConnectionAsync();

        return await connection.QuerySingleAsync<bool>("select words @@ search_query(@word, @word) from notes", new { word });
    }

    /// <summary>Postgres changes this value each time the row is written.</summary>
    private static async Task<string> GetRowVersion(NpgsqlDataSource dataSource)
    {
        await using var connection = await dataSource.OpenConnectionAsync();

        return await connection.QuerySingleAsync<string>("select ctid::text || xmin::text from notes");
    }
}
