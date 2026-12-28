namespace Server.Spaces;

/// <summary>Each role includes the rights of the previous ones. The database stores the numbers.</summary>
public enum Role : short
{
    None = 0,
    Reader = 1,
    Writer = 2,
    Owner = 3,
}
