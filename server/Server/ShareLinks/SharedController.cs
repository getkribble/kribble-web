using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Server.Files;
using Server.Shared;

namespace Server.ShareLinks;

/// <summary>Shared pages for visitors without an account.</summary>
[Route("api/shared/{secret}")]
[AllowAnonymous]
public sealed class SharedController(ShareLinkService shareLinkService, FileService fileService) : ApiController
{
    [HttpGet]
    public Task<SharedContent> GetContent(string secret)
    {
        return shareLinkService.GetContentAsync(secret);
    }

    [HttpGet("notes/{**path}")]
    public Task<SharedNote> GetNote(string secret, string path)
    {
        return shareLinkService.GetNoteAsync(secret, path);
    }

    [HttpGet("files/{**path}")]
    public async Task<IActionResult> DownloadFile(string secret, string path)
    {
        var file = await shareLinkService.GetFileAsync(secret, path);
        var entityTag = new EntityTagHeaderValue($"\"{file.Hash}\"");
        UntrustedFiles.SetResponseHeaders(Response);

        return File(fileService.OpenContent(file), FileContentType.FromPath(path), lastModified: null, entityTag, enableRangeProcessing: true);
    }
}
