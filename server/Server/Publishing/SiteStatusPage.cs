using Microsoft.AspNetCore.Mvc;

namespace Server.Publishing;

public static class SiteStatusPage
{
    /// <summary>Reloads the page every two seconds, until the site is available.</summary>
    private const string RefreshTag = "<meta http-equiv=\"refresh\" content=\"2\">";

    public static ContentResult Create(Site site)
    {
        switch (site.Status)
        {
            case SiteStatus.Waiting:
            case SiteStatus.Building:
                return CreatePage(
                    StatusCodes.Status503ServiceUnavailable,
                    title: "This site is being built",
                    text: "This page opens it automatically when it is ready.",
                    head: RefreshTag);

            case SiteStatus.Failed:
                return CreatePage(
                    StatusCodes.Status404NotFound,
                    title: "This site isn't available",
                    text: "The build failed. An owner can see the details in the space settings.");

            default:
                return CreatePage(
                    StatusCodes.Status404NotFound,
                    title: "This site isn't available",
                    text: "It hasn't been published yet.");
        }
    }

    private static ContentResult CreatePage(int statusCode, string title, string text, string head = "")
    {
        return new ContentResult
        {
            StatusCode = statusCode,
            ContentType = "text/html; charset=utf-8",
            Content =
                $$"""
                <!doctype html>
                <html lang="en">
                <meta charset="utf-8">
                <meta name="viewport" content="width=device-width">
                <link rel="icon" href="data:,">
                {{head}}
                <title>{{title}}</title>
                <style>
                  :root { color-scheme: light dark; }
                  body { display: grid; place-content: center; min-height: 90vh; margin: 0 1.5rem; font: 16px/1.6 system-ui, sans-serif; text-align: center; }
                  h1 { margin: 0; font-size: 1.4rem; }
                  p { margin: 0.4rem 0 0; opacity: 0.7; }
                </style>
                <h1>{{title}}</h1>
                <p>{{text}}</p>
                </html>
                """,
        };
    }
}
