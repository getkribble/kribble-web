namespace Server.Publishing;

/// <summary>
/// A folder of a space that is published as a site, or the whole space when Folder is empty.
/// Target is the name of the publish target, or <see cref="SiteTargets.ThisServer"/>.
/// Generator is its name in the settings, or <see cref="SiteGenerators.Default"/>. Build is
/// the number of the last finished build, or 0. Address is empty before the first build.
/// PagesReadAt is when that build read the pages.
/// </summary>
public sealed record Site(
    Guid Id, Guid SpaceId, string Folder, string Slug, string Target, string Generator, string Address, SiteSettings Settings,
    bool IsPublic, SiteStatus Status, string Log, int Build, DateTime? BuiltAt, DateTime? PagesReadAt)
{
    /// <summary>
    /// The number of pages that were added, changed, moved or deleted after PagesReadAt. Only set in the list of sites.
    /// </summary>
    public int UnpublishedChanges { get; init; }
}

public enum SiteStatus
{
    New,
    Waiting,
    Building,
    Ready,
    Failed,
}

/// <summary>
/// The owner's settings for a site. The engine reads them from site.json, with the same names. Logo is the path
/// of a file in the space; the default is the picture of the team or organisation. SocialLinks are addresses that are shown
/// as icons. Without a landing page, a site starts with the index.md of its folder, or else with its first page.
/// </summary>
public sealed record SiteSettings(
    string Title,
    string? Description = null,
    string? Logo = null,
    string? Colour = null,
    string? Background = null,
    string? DarkBackground = null,
    string? HeadingFont = null,
    LandingPage? Landing = null,
    NavItem[]? Nav = null,
    string[]? SocialLinks = null,
    string? Footer = null,
    Dictionary<string, string>? Languages = null);

/// <summary>
/// The first page of a site. Text is in the page language. The default title and text are those of the site.
/// </summary>
public sealed record LandingPage(
    string? Title = null,
    string? Text = null,
    string? Picture = null,
    NavItem[]? Buttons = null,
    LandingCard[]? Cards = null);

/// <summary>A link or a folder, as in <see cref="NavItem"/>. Picture is the path of a file in the space.</summary>
public sealed record LandingCard(
    string? Text = null, string? Link = null, string? Folder = null, string? Description = null, string? Picture = null);

/// <summary>
/// An entry of the top menu: a link with a text, or a folder. The pages of a folder get
/// their own side menu, and the default text is the name of the folder.
/// </summary>
public sealed record NavItem(string? Text = null, string? Link = null, string? Folder = null);
