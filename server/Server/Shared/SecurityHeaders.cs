namespace Server.Shared;

public static class SecurityHeaders
{
    /// <summary>
    /// Scripts are only allowed from the server itself, so that content of pages can't add any. Pages
    /// can show pictures, videos and players from other sites. Diagrams and colours need inline styles.
    /// </summary>
    private const string AppContentSecurityPolicy =
        "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src * data: blob:; media-src * blob:; frame-src https:; "
        + "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

    public static void UseSecurityHeaders(this IApplicationBuilder app)
    {
        app.Use((httpContext, next) =>
        {
            var headers = httpContext.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";

            var isShared = httpContext.Request.Path.StartsWithSegments("/shared") || httpContext.Request.Path.StartsWithSegments("/api/shared");
            if (isShared)
            {
                headers["X-Robots-Tag"] = "noindex";
            }

            var isSite = httpContext.Request.Path.StartsWithSegments("/sites");
            if (!isSite)
            {
                headers.ContentSecurityPolicy = AppContentSecurityPolicy;
            }

            return next(httpContext);
        });
    }
}
