using System.Security.Cryptography;

namespace Server.Shared;

/// <summary>The address of a space or a site, such as "our-docs".</summary>
public static class Slug
{
    private const int MaxLength = 50;
    private const int RandomEndingLength = 8;

    /// <summary>Allows lower case letters and digits, with single dashes between them.</summary>
    public static bool IsValid(string slug)
    {
        if (slug.Length > MaxLength)
        {
            return false;
        }

        foreach (var part in slug.Split('-'))
        {
            if (part == "" || !part.All(IsLowercaseLetterOrDigit))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>"notes" becomes an address such as "notes-3f9a02c1", which is free and doesn't reveal that others use the name.</summary>
    public static string AddRandomEnding(string slug)
    {
        return $"{slug}-{RandomNumberGenerator.GetHexString(RandomEndingLength, lowercase: true)}";
    }

    private static bool IsLowercaseLetterOrDigit(char character)
    {
        return char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character);
    }
}
