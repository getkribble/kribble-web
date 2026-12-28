namespace Server.Notes;

/// <summary>What is directly in a folder.</summary>
public sealed record FolderContent(List<Subfolder> Subfolders, List<NoteSummary> Pages);

/// <summary>The count includes the pages in folders inside it.</summary>
public sealed record Subfolder(string Path, int PageCount);
