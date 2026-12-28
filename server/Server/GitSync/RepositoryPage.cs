using System.Text;
using Server.Shared;

namespace Server.GitSync;

/// <summary>Path is relative to the connected folder, and Info is what the engine read in the text.</summary>
public sealed record RepositoryPage(string Path, string BlobHash, string Text, PageInfo Info);

/// <summary>
/// Converts between files in git and texts of pages, which have plain line breaks. The
/// original line breaks are restored, because a commit would otherwise change every line.
/// </summary>
public static class RepositoryText
{
    private const string WindowsLineBreak = "\r\n";

    /// <summary>Some programs write this at the beginning of UTF-8 files.</summary>
    private const char ByteOrderMark = '\uFEFF';

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Null when the file isn't valid UTF-8.</summary>
    public static string? TryRead(byte[] content)
    {
        try
        {
            // Postgres can't store the character 0.
            return StrictUtf8.GetString(content).TrimStart(ByteOrderMark).Replace(WindowsLineBreak, "\n").Replace("\0", "");
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>Encodes the text of a page with the line breaks and byte order mark of the old content.</summary>
    public static byte[] Write(string text, byte[] oldContent)
    {
        var oldText = Encoding.UTF8.GetString(oldContent);
        var newText = oldText.Contains(WindowsLineBreak) ? text.Replace("\n", WindowsLineBreak) : text;

        return Encoding.UTF8.GetBytes(oldText.StartsWith(ByteOrderMark) ? ByteOrderMark + newText : newText);
    }
}
