using System.Text.Json;

namespace Server.Tests;

public static class JsonExtensions
{
    public static string GetText(this JsonElement json, string property)
    {
        return json.GetProperty(property).GetString()!;
    }

    public static int GetNumber(this JsonElement json, string property)
    {
        return json.GetProperty(property).GetInt32();
    }

    /// <summary>The same property of every item in a list, as text. Null becomes "".</summary>
    public static string[] GetFromEach(this JsonElement list, string property)
    {
        return list.EnumerateArray().Select(item => item.GetProperty(property).ToString()).ToArray();
    }
}
