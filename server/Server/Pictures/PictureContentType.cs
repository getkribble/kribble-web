namespace Server.Pictures;

/// <summary>
/// Detects the type of a picture from its first bytes, because the file name isn't
/// reliable. SVG isn't supported, because it can contain scripts.
/// </summary>
public static class PictureContentType
{
    public const int HeaderLength = 12;

    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> JpegSignature => [0xFF, 0xD8, 0xFF];

    // A WebP file starts with RIFF, four bytes with its size, and WEBP.
    private static ReadOnlySpan<byte> RiffSignature => "RIFF"u8;
    private static ReadOnlySpan<byte> WebpSignature => "WEBP"u8;
    private const int WebpSignatureStart = 8;

    /// <summary>Returns the content type of a PNG, JPEG or WebP file, or null for anything else.</summary>
    public static string? Detect(ReadOnlySpan<byte> header)
    {
        if (header.StartsWith(PngSignature))
        {
            return "image/png";
        }

        if (header.StartsWith(JpegSignature))
        {
            return "image/jpeg";
        }

        if (header.Length >= HeaderLength && header.StartsWith(RiffSignature) && header[WebpSignatureStart..].StartsWith(WebpSignature))
        {
            return "image/webp";
        }

        return null;
    }
}
