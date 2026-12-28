using Server.Shared;

namespace Server.GitSync;

public static class BranchName
{
    private const int MaxLength = 200;

    private static readonly char[] ForbiddenCharacters = [' ', '~', '^', ':', '?', '*', '[', '\\'];
    private static readonly string[] ForbiddenParts = ["..", "//", "@{"];

    public static void Check(string name)
    {
        var hasForbidden = name.IndexOfAny(ForbiddenCharacters) >= 0 || name.Any(char.IsControl) || ForbiddenParts.Any(name.Contains);
        var hasForbiddenStart = name.StartsWith('-') || name.StartsWith('/');
        var hasForbiddenEnd = name.EndsWith('/') || name.EndsWith('.');
        var hasForbiddenFolder = name.Split('/').Any(part => part.StartsWith('.') || part.EndsWith(".lock", StringComparison.Ordinal));
        if (name.Length is 0 or > MaxLength || hasForbidden || hasForbiddenStart || hasForbiddenEnd || hasForbiddenFolder)
        {
            throw new InvalidRequestException($"\"{name}\" can't be the name of a branch. Use letters, numbers, dashes and slashes.");
        }
    }
}
