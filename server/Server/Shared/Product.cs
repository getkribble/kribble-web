using System.Text.Json;

namespace Server.Shared;

public sealed record Product(string Name, string Command, string Version)
{
    public static Product Current { get; } = Load();

    private static Product Load()
    {
        var file = Path.Combine(AppContext.BaseDirectory, "product.json");
        var json = File.ReadAllText(file);

        return JsonSerializer.Deserialize<Product>(json, JsonSerializerOptions.Web)!;
    }
}
