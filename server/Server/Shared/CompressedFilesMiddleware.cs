using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Net.Http.Headers;

namespace Server.Shared;

public static class CompressedFilesMiddleware
{
    /// <summary>
    /// Sends the .br file that the build creates for each script and style of the web
    /// app, when the browser accepts it. It has about a quarter of the size.
    /// </summary>
    public static void UseCompressedFiles(this WebApplication app)
    {
        var contentTypes = new FileExtensionContentTypeProvider();
        app.Use((context, next) =>
        {
            var path = context.Request.Path;
            var acceptsBrotli = context.Request.Headers.AcceptEncoding.ToString().Contains("br");
            if (!path.StartsWithSegments("/assets") || !acceptsBrotli)
            {
                return next(context);
            }

            var compressedFile = app.Environment.WebRootFileProvider.GetFileInfo(path + ".br");
            if (!compressedFile.Exists || !contentTypes.TryGetContentType(path, out var contentType))
            {
                return next(context);
            }

            context.Response.Headers[HeaderNames.ContentEncoding] = "br";
            context.Response.Headers[HeaderNames.Vary] = HeaderNames.AcceptEncoding;
            context.Response.Headers[HeaderNames.CacheControl] = CacheControl.Forever;
            context.Response.ContentType = contentType;

            return context.Response.SendFileAsync(compressedFile);
        });
    }
}
