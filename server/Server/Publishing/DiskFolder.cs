namespace Server.Publishing;

public sealed class DiskFolder(string rootFolder) : IPublishFolder
{
    public bool IsEmpty()
    {
        return !Directory.Exists(rootFolder) || !Directory.EnumerateFileSystemEntries(rootFolder).Any();
    }

    public string? FindText(string path)
    {
        var file = Path.Combine(rootFolder, path);

        return File.Exists(file) ? File.ReadAllText(file) : null;
    }

    public void WriteFile(string path, Stream content)
    {
        var file = Path.Combine(rootFolder, path);
        var temporaryFile = file + ".new";
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var target = File.Create(temporaryFile))
        {
            content.CopyTo(target);
        }

        File.Move(temporaryFile, file, overwrite: true);
    }

    public void DeleteFile(string path)
    {
        var file = Path.Combine(rootFolder, path);
        if (!File.Exists(file))
        {
            return;
        }

        File.Delete(file);

        // From the file's folder upwards, but never the root folder itself.
        var parentPath = Path.GetDirectoryName(path)!;
        while (parentPath != "")
        {
            var parentFolder = Path.Combine(rootFolder, parentPath);
            if (Directory.EnumerateFileSystemEntries(parentFolder).Any())
            {
                return;
            }

            Directory.Delete(parentFolder);
            parentPath = Path.GetDirectoryName(parentPath)!;
        }
    }

    public void Dispose()
    {
    }
}
