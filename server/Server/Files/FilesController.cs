using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Server.Shared;

namespace Server.Files;

[Route("api/spaces/{space}/files")]
public sealed class FilesController(FileService fileService) : ApiController
{
    [HttpGet]
    public Task<List<StoredFile>> GetFiles(string space)
    {
        return fileService.GetFilesAsync(Caller, space);
    }

    [HttpGet("{**path}")]
    public async Task<IActionResult> DownloadFile(string space, string path)
    {
        var file = await fileService.GetFileAsync(Caller, space, path);
        var content = fileService.OpenContent(file);
        var contentType = FileContentType.FromPath(path);
        var entityTag = new EntityTagHeaderValue($"\"{file.Hash}\"");
        UntrustedFiles.SetResponseHeaders(Response);

        return File(content, contentType, lastModified: null, entityTag, enableRangeProcessing: true);
    }

    /// <summary>Never replaces a file. The editor uses this for pasted pictures.</summary>
    [HttpPost("{**path}")]
    public Task<StoredFile> AddFile(string space, string path, CancellationToken cancellationToken)
    {
        return fileService.AddFileAsync(Caller, space, path, Request.Body, cancellationToken);
    }

    /// <summary>Puts a file at exactly this path. The command line program uses this for pushed folders.</summary>
    [HttpPut("{**path}")]
    public Task<StoredFile> AddOrReplaceFile(string space, string path, CancellationToken cancellationToken)
    {
        return fileService.AddOrReplaceFileAsync(Caller, space, path, Request.Body, cancellationToken);
    }
}
