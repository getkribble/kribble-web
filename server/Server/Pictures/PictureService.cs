using Server.Accounts;
using Server.Files;
using Server.Shared;

namespace Server.Pictures;

public sealed record PictureContent(Stream Content, string ContentType);

/// <summary>The web app resizes and crops the pictures; the server only checks their type and size.</summary>
public sealed class PictureService(PictureRepository pictureRepository, FileStore fileStore)
{
    private const int MaxPictureSize = 1024 * 1024;
    private const int MaxOrganisationNameLength = 100;

    public Task<Organisation> GetOrganisationAsync()
    {
        return pictureRepository.GetOrganisationAsync();
    }

    public async Task SetOrganisationNameAsync(Caller caller, string name)
    {
        caller.RequireAdmin();
        name = name.Trim();
        if (name.Length > MaxOrganisationNameLength)
        {
            throw new InvalidRequestException($"The name can have at most {MaxOrganisationNameLength} characters.");
        }

        await pictureRepository.SetOrganisationNameAsync(name);
    }

    public async Task SetOrganisationPictureAsync(Caller caller, Stream content, CancellationToken cancellationToken)
    {
        caller.RequireAdmin();
        var hash = await SavePictureAsync(content, cancellationToken);
        await pictureRepository.SetOrganisationPictureAsync(hash);
    }

    public async Task DeleteOrganisationPictureAsync(Caller caller)
    {
        caller.RequireAdmin();
        await pictureRepository.SetOrganisationPictureAsync(null);
    }

    public Task<List<UserPicture>> GetUserPicturesAsync()
    {
        return pictureRepository.GetUserPicturesAsync();
    }

    public async Task SetOwnPictureAsync(Caller caller, Stream content, CancellationToken cancellationToken)
    {
        caller.RequirePerson();
        var hash = await SavePictureAsync(content, cancellationToken);
        await pictureRepository.SetUserPictureAsync(caller.UserId, hash);
    }

    public async Task DeleteOwnPictureAsync(Caller caller)
    {
        caller.RequirePerson();
        await pictureRepository.SetUserPictureAsync(caller.UserId, null);
    }

    /// <summary>
    /// Opens a picture by the hash of its file. Without signing in, only the organisation's picture is available,
    /// for the sign-in page. Other files aren't found, because the caller may have no access to their space.
    /// </summary>
    public async Task<PictureContent> OpenPictureAsync(Caller? caller, string hash)
    {
        if (caller is null)
        {
            var organisation = await pictureRepository.GetOrganisationAsync();
            if (organisation.Picture != hash)
            {
                throw new UnauthorizedException();
            }
        }

        var isPicture = await pictureRepository.IsPictureAsync(hash);
        if (!isPicture)
        {
            throw new NotFoundException("There is no such picture.");
        }

        var content = fileStore.Open(hash);
        var header = new byte[PictureContentType.HeaderLength];
        await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false);
        content.Position = 0;
        var contentType = PictureContentType.Detect(header) ?? FileContentType.Unknown;

        return new PictureContent(content, contentType);
    }

    /// <summary>Returns the hash of the saved picture. The calling method has to check the rights.</summary>
    public async Task<string> SavePictureAsync(Stream content, CancellationToken cancellationToken)
    {
        var picture = await content.ReadAtMostAsync(MaxPictureSize, cancellationToken);
        if (picture is null)
        {
            throw new InvalidRequestException("The picture can be at most 1 MB.");
        }

        if (PictureContentType.Detect(picture) is null)
        {
            throw new InvalidRequestException("A picture must be a PNG, JPEG or WebP file.");
        }

        var storedContent = await fileStore.SaveAsync(new MemoryStream(picture), cancellationToken);

        return storedContent.Hash;
    }
}
