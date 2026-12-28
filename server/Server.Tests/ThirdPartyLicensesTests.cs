using System.Text.Json;

namespace Server.Tests;

public sealed class ThirdPartyLicensesTests
{
    [Fact]
    public void Every_package_of_the_server_is_in_the_file_with_the_licences()
    {
        var licenses = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "third-party-licenses.md"));

        Assert.All(GetPackages(), package => Assert.Contains($"- {package}: ", licenses));
    }

    private static List<string> GetPackages()
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Server.Tests.deps.json"));
        using var document = JsonDocument.Parse(json);
        var libraries = document.RootElement.GetProperty("targets").EnumerateObject().Single().Value;
        var server = libraries.EnumerateObject().Single(library => library.Name.StartsWith("Server/")).Value;
        var packages = server.GetProperty("dependencies").EnumerateObject().Select(package => package.Name).ToList();

        Assert.NotEmpty(packages);
        return packages;
    }
}
