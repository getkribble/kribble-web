using System.Text.Json.Serialization;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Blocks;

/// <summary>
/// The addresses of a block's files for browsers. The definition describes how the block
/// becomes HTML, and the behaviour handles its events.
/// </summary>
public sealed record AddedBlock([property: JsonIgnore] string Name, string Definition, string? Styles, string? Behaviour);

/// <summary>
/// Blocks that an administrator added in a folder. The engine reads the folder, and browsers
/// load the files from the server. The format is described in docs/custom-blocks.md.
/// </summary>
public sealed class AddedBlocks(IOptions<Settings> settings)
{
    public const string Address = "/api/blocks";

    private const string DefinitionFile = "block.js";
    private const string StylesFile = "styles.css";
    private const string BehaviourFile = "behaviour.js";

    public IReadOnlyList<AddedBlock> All { get; } = Find(settings.Value.BlocksFolder);

    private static AddedBlock[] Find(string blocksFolder)
    {
        if (blocksFolder == "")
        {
            return [];
        }

        if (!Directory.Exists(blocksFolder))
        {
            throw new InvalidOperationException($"There is no folder \"{blocksFolder}\". Set BlocksFolder to the folder with the custom blocks.");
        }

        return Directory.EnumerateDirectories(blocksFolder)
            .Where(folder => File.Exists(Path.Combine(folder, DefinitionFile)))
            .Order()
            .Select(folder => new AddedBlock(
                Path.GetFileName(folder),
                Definition: GetAddress(folder, DefinitionFile)!,
                Styles: GetAddress(folder, StylesFile),
                Behaviour: GetAddress(folder, BehaviourFile)))
            .ToArray();
    }

    /// <summary>
    /// All files in the folders of the blocks. A definition can import more files than the three standard ones.
    /// </summary>
    public string[] GetFiles()
    {
        var blocksFolder = settings.Value.BlocksFolder;

        return All
            .Select(block => Path.Combine(blocksFolder, block.Name))
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(blocksFolder, file).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Null when the block doesn't have the file.</summary>
    private static string? GetAddress(string folder, string file)
    {
        return File.Exists(Path.Combine(folder, file)) ? $"{Address}/{Path.GetFileName(folder)}/{file}" : null;
    }
}

public static class AddedBlockFiles
{
    /// <summary>Serves the files of the added blocks. Like the web app, they are public.</summary>
    public static void UseAddedBlocks(this WebApplication app)
    {
        var blocksFolder = app.Services.GetRequiredService<IOptions<Settings>>().Value.BlocksFolder;
        if (app.Services.GetRequiredService<AddedBlocks>().All.Count == 0)
        {
            return;
        }

        app.UseStaticFiles(new StaticFileOptions
        {
            RequestPath = AddedBlocks.Address,
            FileProvider = new PhysicalFileProvider(Path.GetFullPath(blocksFolder)),
            ServeUnknownFileTypes = true,
            OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = CacheControl.Revalidate,
        });
    }
}
