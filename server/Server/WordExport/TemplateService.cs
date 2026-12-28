using Server.Accounts;
using Server.Shared;
using Server.Teams;

namespace Server.WordExport;

public sealed class TemplateService(TemplateRepository templateRepository, TeamService teamService, Engine engine)
{
    private const int MaxSize = 20 * 1024 * 1024;
    private const int MaxNameLength = 100;

    public async Task<List<Template>> GetTemplatesAsync(Caller caller, string teamSlug)
    {
        var team = await teamService.RequireManagerAsync(caller, teamSlug);

        return await templateRepository.GetTemplatesAsync(team.Slug);
    }

    /// <summary>The default template, which can be downloaded as a starting point for others.</summary>
    public Task<byte[]> GetBuiltInTemplateAsync()
    {
        return engine.GetBuiltInTemplateAsync();
    }

    public async Task<WordFile> GetTemplateFileAsync(Caller caller, string teamSlug, Guid id)
    {
        var team = await teamService.RequireManagerAsync(caller, teamSlug);
        var template = await templateRepository.GetTemplateAsync(team.Slug, id);
        var content = await templateRepository.GetTemplateContentAsync(id);

        return new WordFile(template.Name + ".docx", content);
    }

    public async Task AddOrReplaceTemplateAsync(
        Caller caller, string teamSlug, string name, Stream content, CancellationToken cancellationToken)
    {
        var team = await teamService.RequireManagerAsync(caller, teamSlug);
        name = name.Trim();
        if (name.Length is 0 or > MaxNameLength)
        {
            throw new InvalidRequestException($"Give the template a name of at most {MaxNameLength} characters.");
        }

        var file = await content.ReadAtMostAsync(MaxSize, cancellationToken);
        if (file is null)
        {
            throw new InvalidRequestException($"A template can have at most {MaxSize / 1024 / 1024} MB.");
        }

        var fields = await engine.GetTemplateFieldsAsync(file);
        await templateRepository.AddOrReplaceTemplateAsync(team.Id, name, fields, file);
    }

    public async Task DeleteTemplateAsync(Caller caller, string teamSlug, Guid id)
    {
        var team = await teamService.RequireManagerAsync(caller, teamSlug);
        await templateRepository.DeleteTemplateAsync(team.Id, id);
    }
}
