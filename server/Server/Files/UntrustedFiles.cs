using Server.Shared;

namespace Server.Files;

public static class UntrustedFiles
{
    /// <summary>
    /// Uploads can be web pages or SVGs with scripts. These headers prevent the scripts
    /// from running with the rights of the visitor.
    /// </summary>
    public static void SetResponseHeaders(HttpResponse response)
    {
        response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; style-src 'unsafe-inline'; img-src data:; media-src 'self'";
        response.Headers.XContentTypeOptions = "nosniff";
        response.Headers.CacheControl = CacheControl.PrivateRevalidate;
    }
}
