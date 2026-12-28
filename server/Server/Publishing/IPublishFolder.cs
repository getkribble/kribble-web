namespace Server.Publishing;

/// <summary>
/// The folder of one site at a <see cref="FolderTarget"/>, on this or another server.
/// Paths are relative to it and have slashes.
/// </summary>
public interface IPublishFolder : IDisposable
{
    /// <summary>True also when the folder doesn't exist.</summary>
    bool IsEmpty();

    /// <summary>Null when the file doesn't exist.</summary>
    string? FindText(string path);

    /// <summary>
    /// Replaces a file in one step, so that visitors never get incomplete files. Creates missing folders.
    /// </summary>
    void WriteFile(string path, Stream content);

    /// <summary>
    /// Deletes a file, and the folders that are empty afterwards. Does nothing when there is no such file.
    /// </summary>
    void DeleteFile(string path);
}
