using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.WordExport;

/// <summary>The Word templates of a team, for its owners. Exports get the templates through the space.</summary>
[Route("api/teams/{team}/templates")]
public sealed class TemplatesController(TemplateService templateService) : ApiController
{
    [HttpGet]
    public Task<List<Template>> GetTemplates(string team)
    {
        return templateService.GetTemplatesAsync(Caller, team);
    }

    /// <summary>The same for all teams.</summary>
    [HttpGet("~/api/templates/built-in")]
    public async Task<IActionResult> DownloadBuiltInTemplate()
    {
        var content = await templateService.GetBuiltInTemplateAsync();

        return File(content, DocumentService.ContentType, "template.docx");
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> DownloadTemplate(string team, Guid id)
    {
        var template = await templateService.GetTemplateFileAsync(Caller, team, id);

        return File(template.Content, DocumentService.ContentType, template.FileName);
    }

    /// <summary>The body is the Word file. It replaces a template with the same name.</summary>
    [HttpPost]
    public async Task<IActionResult> AddOrReplaceTemplate(string team, string name, CancellationToken cancellationToken)
    {
        await templateService.AddOrReplaceTemplateAsync(Caller, team, name, Request.Body, cancellationToken);

        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteTemplate(string team, Guid id)
    {
        await templateService.DeleteTemplateAsync(Caller, team, id);

        return NoContent();
    }
}
