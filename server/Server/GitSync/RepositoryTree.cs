using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// The files in a folder of a commit. Files has everything that isn't a page; the space
/// only gets those that its pages link to.
/// </summary>
public sealed record RepositoryTree(Dictionary<string, GitFile> Pages, Dictionary<string, GitFile> Files, List<SkippedFile> SkippedFiles)
{
    private const int MaxPages = 10_000;

    public static RepositoryTree Create(IEnumerable<GitFile> files)
    {
        var tree = new RepositoryTree(Pages: [], Files: [], SkippedFiles: []);

        // Names that differ only in case aren't possible on Windows and macOS, or in a space.
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            // Such as .github or .gitignore, which aren't content.
            var isHidden = file.Path.Split('/').Any(name => name.StartsWith('.'));
            if (isHidden)
            {
                continue;
            }

            var isPage = PagePath.IsPage(file.Path);
            var reason = GetReasonToSkip(file.Path, isPage);
            if (reason is null && !paths.Add(file.Path))
            {
                reason = "Another file has the same name with different capitalization.";
            }

            if (reason is null)
            {
                (isPage ? tree.Pages : tree.Files).Add(file.Path, file);
            }
            else if (isPage)
            {
                tree.SkippedFiles.Add(new SkippedFile(file.Path, reason));
            }
        }

        if (tree.Pages.Count > MaxPages)
        {
            throw new GitException($"There are {tree.Pages.Count} pages in this folder. Choose one with at most {MaxPages}.");
        }

        return tree;
    }

    private static string? GetReasonToSkip(string path, bool isPage)
    {
        try
        {
            if (isPage)
            {
                PagePath.CheckPage(path);
            }
            else
            {
                PagePath.CheckNames(path);
            }

            return null;
        }
        catch (InvalidRequestException exception)
        {
            return exception.Message;
        }
    }
}
