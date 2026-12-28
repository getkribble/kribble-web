using Server.GitSync;
using Server.Ldap;
using Server.Publishing;

namespace Server.Shared;

/// <summary>
/// The settings of an installation, from appsettings.json or the environment. The
/// property names are the names of the settings, which appsettings.example.json explains.
/// </summary>
public sealed class Settings
{
    /// <summary>
    /// The address of this server, such as https://kribble.example.com. Only sites need
    /// it, for search engines and link previews, and also work without it.
    /// </summary>
    public string Address { get; set; } = "";

    public string Database { get; set; } = "";

    /// <summary>The folder for uploaded files, built sites and clones of git repositories.</summary>
    public string Data { get; set; } = "data";

    /// <summary>The path of the engine, engine.mjs, which implements the page language.</summary>
    public string Engine { get; set; } = "";

    /// <summary>The languages for word forms in the search, by their Postgres names. The default is English.</summary>
    public string[] SearchLanguages { get; set; } = [];

    /// <summary>A folder with additional blocks for pages, besides the built-in ones.</summary>
    public string BlocksFolder { get; set; } = "";

    /// <summary>The programs that build sites. The first one is the default. Publishing is off without any.</summary>
    public GeneratorSettings[] Generators { get; set; } = [];

    /// <summary>
    /// The Node.js program for the engine and the generators. The name isn't "Node",
    /// because pnpm sets an environment variable NODE, which would override the setting.
    /// </summary>
    public string NodeProgram { get; set; } = "node";

    public TargetSettings[] Targets { get; set; } = [];

    /// <summary>
    /// The networks of the proxies in front of the server, such as 10.0.0.5/32. Forwarded addresses
    /// are only accepted from these and from this computer. The default is all private networks.
    /// </summary>
    public string[] Proxies { get; set; } = [];

    public LdapSettings[] Directories { get; set; } = [];

    /// <summary>Git repositories that folders can be connected to. Requires the program git.</summary>
    public GitHostSettings[] GitHosts { get; set; } = [];

    /// <summary>The largest size of an uploaded file, in bytes.</summary>
    public long MaxFileSize { get; set; } = 100 * 1024 * 1024;
}
