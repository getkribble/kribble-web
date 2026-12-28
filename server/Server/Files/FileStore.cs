using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Files;

/// <summary>The SHA-256 hash and the size in bytes of stored contents.</summary>
public sealed record StoredContent(string Hash, long Size);

/// <summary>
/// Stores the contents of files in the data folder, named after their hash. Identical contents are stored once.
/// </summary>
public sealed class FileStore(IOptions<Settings> settings)
{
    private string RootFolder => Path.Combine(settings.Value.Data, "files");

    private string UploadsFolder => Path.Combine(settings.Value.Data, "uploads");

    public long MaxFileSize => settings.Value.MaxFileSize;

    public string TooLargeMessage => $"A file can be at most {MaxFileSize / 1024 / 1024} MB.";

    /// <summary>The first two characters of the hash are a subfolder, which keeps folders small.</summary>
    private string GetFilePath(string hash)
    {
        return Path.Combine(RootFolder, hash[..2], hash);
    }

    public async Task<StoredContent> SaveAsync(Stream content, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(UploadsFolder);
        var temporaryFile = Path.Combine(UploadsFolder, Path.GetRandomFileName());
        try
        {
            var storedContent = await WriteAsync(content, temporaryFile, cancellationToken);
            var file = GetFilePath(storedContent.Hash);
            if (File.Exists(file))
            {
                // Counts as new again, so that the cleanup doesn't delete it.
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                MoveUnlessStored(temporaryFile, file);
            }

            return storedContent;
        }
        finally
        {
            File.Delete(temporaryFile);
        }
    }

    private static void MoveUnlessStored(string temporaryFile, string file)
    {
        try
        {
            File.Move(temporaryFile, file);
        }
        catch (IOException) when (File.Exists(file))
        {
            // Another upload stored the same contents at the same time.
        }
    }

    private async Task<StoredContent> WriteAsync(Stream content, string path, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var file = File.Create(path);
        var buffer = new byte[81920];

        while (true)
        {
            var readCount = await content.ReadAsync(buffer, cancellationToken);
            if (readCount == 0)
            {
                break;
            }

            if (file.Length + readCount > MaxFileSize)
            {
                throw new InvalidRequestException(TooLargeMessage);
            }

            hash.AppendData(buffer, 0, readCount);
            await file.WriteAsync(buffer.AsMemory(0, readCount), cancellationToken);
        }

        return new StoredContent(Convert.ToHexStringLower(hash.GetHashAndReset()), file.Length);
    }

    public Stream Open(string hash)
    {
        return File.OpenRead(GetFilePath(hash));
    }

    public async Task CopyToFileAsync(string hash, string targetFile)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
        await using var source = Open(hash);
        await using var target = File.Create(targetFile);
        await source.CopyToAsync(target);
    }

    /// <summary>The hashes of the contents that were last stored before a time (UTC).</summary>
    public List<string> GetHashesStoredBefore(DateTime time)
    {
        var hashes = new List<string>();
        if (!Directory.Exists(RootFolder))
        {
            return hashes;
        }

        foreach (var file in Directory.EnumerateFiles(RootFolder, "*", SearchOption.AllDirectories))
        {
            if (File.GetLastWriteTimeUtc(file) < time)
            {
                hashes.Add(Path.GetFileName(file));
            }
        }

        return hashes;
    }

    /// <summary>Deletes uploads that were interrupted before a time (UTC).</summary>
    public void DeleteUploadsBefore(DateTime time)
    {
        if (!Directory.Exists(UploadsFolder))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(UploadsFolder))
        {
            if (File.GetLastWriteTimeUtc(file) < time)
            {
                File.Delete(file);
            }
        }
    }

    public void Delete(string hash)
    {
        File.Delete(GetFilePath(hash));
    }
}
