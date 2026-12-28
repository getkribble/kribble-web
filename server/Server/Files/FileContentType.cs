using Microsoft.AspNetCore.StaticFiles;

namespace Server.Files;

public static class FileContentType
{
    public const string Unknown = "application/octet-stream";

    private static readonly FileExtensionContentTypeProvider Provider = new();

    public static string FromPath(string path)
    {
        return Provider.TryGetContentType(path, out var contentType) ? contentType : Unknown;
    }
}
