namespace Server.Shared;

/// <summary>There is already a row with this key, such as another space with the same address.</summary>
public sealed class DuplicateKeyException(Exception innerException)
    : Exception("There is already a row with this key.", innerException);

/// <summary>A row refers to one that doesn't exist, such as a space to a deleted team.</summary>
public sealed class BrokenReferenceException(Exception innerException)
    : Exception("A referenced row doesn't exist.", innerException);
