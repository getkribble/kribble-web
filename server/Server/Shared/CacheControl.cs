namespace Server.Shared;

public static class CacheControl
{
    /// <summary>For addresses with a hash, which change with the contents.</summary>
    public const string Forever = "public, max-age=31536000, immutable";

    /// <summary>Like <see cref="Forever"/>, for responses to a single user.</summary>
    public const string PrivateForever = "private, max-age=31536000, immutable";

    /// <summary>The browser may keep it, but has to check each time whether it is still current.</summary>
    public const string Revalidate = "no-cache";

    /// <summary>Like <see cref="Revalidate"/>, for responses to a single user.</summary>
    public const string PrivateRevalidate = "private, no-cache";
}
