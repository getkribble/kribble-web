namespace Server.Spaces;

/// <summary>The addresses of hidden spaces. They contain a ~, which isn't allowed for other spaces.</summary>
public static class HiddenSlug
{
    public static string Create(Guid id)
    {
        return "~" + id.ToString("n");
    }
}
