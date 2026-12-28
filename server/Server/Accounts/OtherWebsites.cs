namespace Server.Accounts;

public static class OtherWebsites
{
    /// <summary>
    /// Refuses changes that another website sends with the session of a visitor. The browser already withholds
    /// the cookie from most websites, but not from those on another subdomain of the same company.
    /// </summary>
    public static void UseSessionOnlyFromOwnPages(this IApplicationBuilder app)
    {
        app.Use((httpContext, next) =>
        {
            var request = httpContext.Request;
            var isChange = !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method);
            var hasSession = request.Cookies.ContainsKey(CallerAuthenticationHandler.SessionCookieName);
            if (isChange && hasSession && IsFromOtherWebsite(request))
            {
                httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;

                return Task.CompletedTask;
            }

            return next(httpContext);
        });
    }

    private static bool IsFromOtherWebsite(HttpRequest request)
    {
        var site = request.Headers["Sec-Fetch-Site"].ToString();
        if (site != "")
        {
            return site is "same-site" or "cross-site";
        }

        // Browsers leave out Sec-Fetch-Site over plain HTTP.
        var origin = request.Headers.Origin.ToString();

        return origin != "" && !origin.EndsWith("://" + request.Host.Value, StringComparison.OrdinalIgnoreCase);
    }
}
