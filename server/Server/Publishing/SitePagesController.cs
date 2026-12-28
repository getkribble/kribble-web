using Microsoft.AspNetCore.Mvc;
using Server.Accounts;
using Server.Files;
using Server.Shared;

namespace Server.Publishing;

/// <summary>Serves the sites on this server. Not part of the API, because it returns web pages.</summary>
public sealed class SitePagesController(SiteService siteService, ThisServerTarget thisServerTarget) : ControllerBase
{
    /// <summary>Generators put a hash in the names of the files in this folder.</summary>
    private const string HashedFilesFolder = "assets/";

    [HttpGet("/sites/{slug}/{**path}")]
    public async Task<IActionResult> GetPage(string slug, string? path)
    {
        var site = await siteService.GetSiteForVisitorAsync(HttpContext.FindCaller(), slug);

        // Relative links in the page only work when the address ends in a slash.
        var isMissingSlash = path is null && !Request.Path.Value!.EndsWith('/');
        if (isMissingSlash)
        {
            return Redirect(ThisServerTarget.GetPath(site));
        }

        var isBeforeFirstBuild = site.Target == SiteTargets.ThisServer && site.Build == 0;
        if (isBeforeFirstBuild)
        {
            Response.Headers.CacheControl = "no-store";

            return SiteStatusPage.Create(site);
        }

        path ??= "";
        SetResponseHeaders(site, path);

        var file = thisServerTarget.FindFile(site, path);
        if (file is not null)
        {
            return PhysicalFile(file, GetContentType(file), enableRangeProcessing: true);
        }

        Response.StatusCode = StatusCodes.Status404NotFound;
        var notFoundPage = thisServerTarget.FindFile(site, "404.html");

        return notFoundPage is null ? NotFound() : PhysicalFile(notFoundPage, "text/html");
    }

    /// <summary>
    /// Adds the encoding to text types, because browsers can't detect it for files such as a page's markdown.
    /// </summary>
    private static string GetContentType(string file)
    {
        var contentType = FileContentType.FromPath(file);

        return contentType.StartsWith("text/", StringComparison.Ordinal) ? contentType + "; charset=utf-8" : contentType;
    }

    private void SetResponseHeaders(Site site, string path)
    {
        var isUploadedFile = path.Split('/').Contains(PagePath.FilesFolder);
        if (isUploadedFile)
        {
            UntrustedFiles.SetResponseHeaders(Response);
            return;
        }

        var hasHashInName = path.StartsWith(HashedFilesFolder, StringComparison.Ordinal);
        if (!hasHashInName)
        {
            Response.Headers.CacheControl = CacheControl.Revalidate;
            return;
        }

        // One of these files is the search index, which has the text of all pages.
        Response.Headers.CacheControl = site.IsPublic ? CacheControl.Forever : CacheControl.PrivateForever;
    }
}
