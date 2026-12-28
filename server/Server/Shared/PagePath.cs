namespace Server.Shared;

/// <summary>
/// The rules for paths in a space. Every path must also be valid on Windows, macOS and Linux,
/// because spaces can be pulled into folders. The checks throw when a path breaks a rule.
/// </summary>
public static class PagePath
{
    public const string PageExtension = ".md";

    /// <summary>The name of the folders for uploaded files, next to the pages that use them.</summary>
    public const string FilesFolder = "_assets";

    private const int MaxLength = 400;

    // Not allowed on Windows, except for # and %, which have a meaning in links.
    private static readonly char[] ForbiddenCharacters = ['\\', ':', '*', '?', '"', '<', '>', '|', '#', '%'];

    private static readonly HashSet<string> WindowsDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    public static bool IsPage(string path)
    {
        return path.EndsWith(PageExtension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for a file in a folder for uploaded files. Files from git repositories can be elsewhere.</summary>
    public static bool IsInFilesFolder(string path)
    {
        var folders = path.Split('/')[..^1];

        return folders.Contains(FilesFolder);
    }

    public static void CheckPage(string path)
    {
        CheckNames(path);

        if (!IsPage(path) || Path.GetFileNameWithoutExtension(path).Length == 0)
        {
            throw new InvalidRequestException($"A page's path ends in {PageExtension}.");
        }

        if (IsInFilesFolder(path))
        {
            throw new InvalidRequestException($"The folder {FilesFolder} is for files.");
        }
    }

    public static void CheckFile(string path)
    {
        CheckNames(path);

        if (IsPage(path) || !IsInFilesFolder(path))
        {
            throw new InvalidRequestException($"Files go in a folder called {FilesFolder}.");
        }
    }

    public static void CheckNames(string path)
    {
        if (path.Length is 0 or > MaxLength)
        {
            throw new InvalidRequestException($"A path has between 1 and {MaxLength} characters.");
        }

        foreach (var name in path.Split('/'))
        {
            if (!IsAllowedOnEveryComputer(name))
            {
                throw new InvalidRequestException($"\"{name}\" isn't a valid file name on all operating systems.");
            }
        }
    }

    private static bool IsAllowedOnEveryComputer(string name)
    {
        if (name.Length == 0 || name != name.Trim())
        {
            return false;
        }

        if (name.StartsWith('.') || name.EndsWith('.'))
        {
            return false;
        }

        if (name.IndexOfAny(ForbiddenCharacters) >= 0 || name.Any(char.IsControl))
        {
            return false;
        }

        // Windows also refuses a device name with an extension: con.md.
        var nameBeforeFirstDot = name.Split('.')[0];

        return !WindowsDeviceNames.Contains(nameBeforeFirstDot);
    }
}
