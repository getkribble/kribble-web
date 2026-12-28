using System.Text.RegularExpressions;
using Server.Shared;

namespace Server.GitSync;

/// <summary>
/// A template for the messages of commits, such as "docs: {{change}}". Owners of the
/// space can set it for each connected folder.
/// </summary>
public static partial class CommitMessageTemplate
{
    private const string DefaultTemplate = "{{Change}}";
    private const int MaxLength = 1000;

    [GeneratedRegex(@"\{\{\s*(.*?)\s*\}\}")]
    private static partial Regex Placeholder();

    /// <summary>
    /// Returns the template in its stored form, or throws when it is invalid. Empty means the default message.
    /// </summary>
    public static string Check(string template)
    {
        var cleaned = template.ReplaceLineEndings("\n").Trim();
        if (cleaned == "")
        {
            return "";
        }

        if (cleaned.Length > MaxLength)
        {
            throw new InvalidRequestException($"The commit message can have up to {MaxLength} characters.");
        }

        var values = CreateValues(change: "Change", author: "", branch: "");
        var names = Placeholder().Matches(cleaned).Select(match => match.Groups[1].Value).ToList();
        var unknownName = names.Find(name => !values.ContainsKey(name));
        if (unknownName is not null)
        {
            var knownPlaceholders = string.Join(", ", values.Keys.Select(name => $"{{{{{name}}}}}"));

            throw new InvalidRequestException($"The commit message can't use {{{{{unknownName}}}}}. Available: {knownPlaceholders}.");
        }

        if (!names.Exists(name => name.Equals("Change", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidRequestException("The commit message must contain {{Change}} or {{change}}.");
        }

        return cleaned;
    }

    /// <param name="template">A checked template, or "" for the default message.</param>
    /// <param name="change">A description such as "Update Setup guide".</param>
    public static string Fill(string template, string change, string author, string branch)
    {
        var values = CreateValues(change, author, branch);
        var usedTemplate = template == "" ? DefaultTemplate : template;

        return Placeholder().Replace(usedTemplate, match => values[match.Groups[1].Value]);
    }

    private static Dictionary<string, string> CreateValues(string change, string author, string branch)
    {
        return new Dictionary<string, string>
        {
            ["Change"] = change,
            ["change"] = char.ToLowerInvariant(change[0]) + change[1..],
            ["Author"] = author,
            ["Branch"] = branch,
        };
    }
}
