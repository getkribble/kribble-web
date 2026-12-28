using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Accounts;
using Server.Shared;

namespace Server.Pictures;

public sealed record UpdateOrganisationRequest(string Name);

/// <summary>When a picture is set, the body of the request is the picture itself.</summary>
[Route("api")]
public sealed class PicturesController(PictureService pictureService) : ApiController
{
    /// <summary>The hashes of the pictures by user id. Users without a picture are left out.</summary>
    [HttpGet("pictures")]
    public async Task<Dictionary<Guid, string>> GetUserPictures()
    {
        var pictures = await pictureService.GetUserPicturesAsync();

        return pictures.ToDictionary(picture => picture.UserId, picture => picture.Picture);
    }

    [HttpGet("pictures/{hash}")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadPicture(string hash)
    {
        var picture = await pictureService.OpenPictureAsync(HttpContext.FindCaller(), hash);
        Response.Headers.CacheControl = CacheControl.PrivateForever;
        Response.Headers.XContentTypeOptions = "nosniff";

        return File(picture.Content, picture.ContentType);
    }

    [HttpPut("me/picture")]
    public async Task<IActionResult> SetOwnPicture(CancellationToken cancellationToken)
    {
        await pictureService.SetOwnPictureAsync(Caller, Request.Body, cancellationToken);

        return NoContent();
    }

    [HttpDelete("me/picture")]
    public async Task<IActionResult> DeleteOwnPicture()
    {
        await pictureService.DeleteOwnPictureAsync(Caller);

        return NoContent();
    }

    [HttpPut("organisation")]
    public async Task<IActionResult> UpdateOrganisation(UpdateOrganisationRequest request)
    {
        await pictureService.SetOrganisationNameAsync(Caller, request.Name);

        return NoContent();
    }

    [HttpPut("organisation/picture")]
    public async Task<IActionResult> SetOrganisationPicture(CancellationToken cancellationToken)
    {
        await pictureService.SetOrganisationPictureAsync(Caller, Request.Body, cancellationToken);

        return NoContent();
    }

    [HttpDelete("organisation/picture")]
    public async Task<IActionResult> DeleteOrganisationPicture()
    {
        await pictureService.DeleteOrganisationPictureAsync(Caller);

        return NoContent();
    }
}
