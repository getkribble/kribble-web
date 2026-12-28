using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.WordExport;

/// <summary>Template is the id, or null for the built-in one. Fields are values for the template's fields.</summary>
public sealed record ExportRequest(Guid? Template = null, Dictionary<string, string>? Fields = null);

[Route("api/spaces/{space}")]
public sealed class ExportController(DocumentService documentService) : ApiController
{
    [HttpGet("templates")]
    public Task<List<Template>> GetTemplates(string space)
    {
        return documentService.GetTemplatesAsync(Caller, space);
    }

    [HttpPost("export/{**path}")]
    public async Task<IActionResult> Export(string space, string path, ExportRequest request)
    {
        var fields = request.Fields ?? [];
        var document = await documentService.ExportAsync(Caller, space, path, request.Template, fields);

        return File(document.Content, DocumentService.ContentType, document.FileName);
    }
}
