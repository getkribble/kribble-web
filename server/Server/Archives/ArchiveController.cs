using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Archives;

[Route("api/spaces/{space}/archive")]
public sealed class ArchiveController(ArchiveService archiveService) : ApiController
{
    [HttpGet]
    public async Task<IActionResult> Export(string space, string folder = "")
    {
        var zip = await archiveService.ExportAsync(Caller, space, folder);
        var name = folder == "" ? space : folder.Split('/')[^1];

        return File(zip, "application/zip", $"{name}.zip");
    }

    /// <summary>The body is the file itself, and <paramref name="name"/> its file name.</summary>
    [HttpPost]
    public Task<ImportResult> Import(string space, CancellationToken cancellationToken, string name = "", string folder = "")
    {
        return archiveService.ImportAsync(Caller, space, folder, name, Request.Body, cancellationToken);
    }
}
