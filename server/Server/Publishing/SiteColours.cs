using System.Globalization;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// Validates the colours of a site. This also prevents other CSS from getting into the site's styles.
/// </summary>
public static class SiteColours
{
    /// <summary>
    /// Limits for the brightness of backgrounds (0 to 255). Text is black on light pages and white on dark ones.
    /// </summary>
    private const double MinBrightnessOnLight = 180;
    private const double MaxBrightnessOnDark = 75;

    public static void Check(SiteSettings settings)
    {
        CheckColour(settings.Colour);
        CheckColour(settings.Background);
        CheckColour(settings.DarkBackground);

        if (!string.IsNullOrEmpty(settings.Background) && GetBrightness(settings.Background) < MinBrightnessOnLight)
        {
            throw new InvalidRequestException("The light background has too little contrast with the text. Choose a lighter colour.");
        }

        if (!string.IsNullOrEmpty(settings.DarkBackground) && GetBrightness(settings.DarkBackground) > MaxBrightnessOnDark)
        {
            throw new InvalidRequestException("The dark background has too little contrast with the text. Choose a darker colour.");
        }
    }

    /// <summary>Allows # and six hexadecimal digits, or nothing.</summary>
    private static void CheckColour(string? colour)
    {
        const int length = 7;

        if (string.IsNullOrEmpty(colour))
        {
            return;
        }

        var isColour = colour.Length == length && colour[0] == '#' && colour[1..].All(char.IsAsciiHexDigit);
        if (!isColour)
        {
            throw new InvalidRequestException("Enter colours as hex values, such as #3b82f6.");
        }
    }

    /// <summary>The perceived brightness, from 0 to 255. Green looks brightest and blue darkest.</summary>
    private static double GetBrightness(string colour)
    {
        var red = int.Parse(colour[1..3], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var green = int.Parse(colour[3..5], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var blue = int.Parse(colour[5..7], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        return (0.299 * red) + (0.587 * green) + (0.114 * blue);
    }
}
