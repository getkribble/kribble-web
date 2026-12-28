using Microsoft.Extensions.Configuration;
using Server.Shared;

namespace Server.Tests;

public sealed class SettingsExampleTests
{
    /// <summary>Settings that ASP.NET reads from the same file.</summary>
    private static readonly string[] AspNetSettings = ["AllowedHosts", "Logging"];

    /// <summary>The build copies the example next to the server.</summary>
    private static readonly IConfigurationRoot Example = new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.example.json"))
        .Build();

    [Fact]
    public void The_example_has_every_setting_and_no_others()
    {
        CheckNames(typeof(Settings), [Example], AspNetSettings);
    }

    [Fact]
    public void The_example_has_values_that_the_server_accepts()
    {
        var settings = Example.Get<Settings>()!;

        Assert.All(settings.GitHosts, host => host.Validate());
        Assert.All(settings.Targets, target => target.Validate());
    }

    /// <summary>Compares the properties of a class with the names that its examples have together.</summary>
    private static void CheckNames(Type settingsClass, IConfiguration[] examples, string[] otherNames)
    {
        var properties = settingsClass.GetProperties().Where(property => property.CanWrite).ToList();
        var expectedNames = properties.Select(property => property.Name).Concat(otherNames).Order();
        var names = examples.SelectMany(example => example.GetChildren()).Select(setting => setting.Key).Distinct().Order();
        Assert.Equal(expectedNames, names);

        foreach (var property in properties)
        {
            var itemType = property.PropertyType.GetElementType();
            var isListOfSettings = itemType != null && itemType != typeof(string);
            if (isListOfSettings)
            {
                var items = examples.SelectMany(example => example.GetSection(property.Name).GetChildren());
                CheckNames(itemType!, [.. items], otherNames: []);
            }
        }
    }
}
