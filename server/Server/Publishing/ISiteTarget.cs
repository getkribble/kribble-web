namespace Server.Publishing;

public interface ISiteTarget
{
    /// <summary>
    /// The address of the site, such as https://docs.example.com/. The build needs it for
    /// the links. For sites on this server, it may only be a path.
    /// </summary>
    Task<string> GetAddressAsync(Site site, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes a finished build, and removes files of the previous one.
    /// <see cref="Site.Build"/> is still the number of the previous build.
    /// </summary>
    Task PublishAsync(Site site, string buildFolder, CancellationToken cancellationToken);

    /// <summary>Does nothing when the site isn't there.</summary>
    Task UnpublishAsync(Site site, CancellationToken cancellationToken);
}
