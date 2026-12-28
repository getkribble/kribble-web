using Microsoft.Extensions.Options;
using Server.Shared;

namespace Server.Publishing;

/// <summary>
/// One generator, from "Generators" in the settings. The property names are the names of the settings.
/// </summary>
public sealed class GeneratorSettings
{
    /// <summary>Sites store this name, so it must not change later.</summary>
    public string Name { get; set; } = "";

    public string Folder { get; set; } = "";
}

public sealed class SiteGenerators
{
    /// <summary>The <see cref="Site.Generator"/> of a site that uses the default one.</summary>
    public const string Default = "";

    private readonly List<SiteGenerator> generators = [];

    public SiteGenerators(IOptions<Settings> settings)
    {
        foreach (var generatorSettings in settings.Value.Generators)
        {
            var generator = new SiteGenerator(generatorSettings, settings.Value.NodeProgram);
            if (Names.Contains(generator.Name))
            {
                throw new InvalidOperationException($"Two generators have the name {generator.Name}.");
            }

            generators.Add(generator);
        }
    }

    public List<string> Names => generators.ConvertAll(generator => generator.Name);

    public bool IsAvailable => generators.Count > 0;

    /// <summary>Null when the generator isn't in the settings any more.</summary>
    public SiteGenerator? FindGenerator(string name)
    {
        if (name == Default)
        {
            return generators.FirstOrDefault();
        }

        return generators.Find(generator => generator.Name == name);
    }
}
