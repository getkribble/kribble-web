namespace Server.ShareLinks;

/// <summary>
/// Converts between the paths in a space and those that visitors of a link see. The names of the folders around
/// the shared page or folder are replaced, because they can be confidential. Their number stays the same,
/// so that relative links still work: Customers/Bank/Offer/prices.md becomes */*/Offer/prices.md.
/// </summary>
public sealed class SharedPaths
{
    /// <summary>Not allowed in the name of a folder.</summary>
    private const string HiddenName = "*";

    private readonly string[] outerFolders;

    public SharedPaths(string sharedPath)
    {
        outerFolders = sharedPath.Split('/')[..^1];
    }

    /// <summary>For the path of the shared page or folder, or one in it.</summary>
    public string Hide(string path)
    {
        var parts = path.Split('/');
        Array.Fill(parts, HiddenName, 0, outerFolders.Length);

        return string.Join('/', parts);
    }

    /// <summary>For any path that a visitor requests, also one outside of the shared folder.</summary>
    public string Reveal(string path)
    {
        var parts = path.Split('/');
        for (var i = 0; i < outerFolders.Length && i < parts.Length && parts[i] == HiddenName; i++)
        {
            parts[i] = outerFolders[i];
        }

        return string.Join('/', parts);
    }
}
