using Server.Shared;
using Server.Spaces;

namespace Server.GitSync;

public sealed class GitBranchRules(GitConnectionRepository gitConnectionRepository)
{
    /// <summary>
    /// Throws for a page or file on a read-only branch. In the hidden space of a git
    /// branch, it also throws for paths outside the connected folder.
    /// </summary>
    public async Task CheckCanChangeAsync(Space space, string path)
    {
        var branches = await gitConnectionRepository.GetBranchesInSpaceAsync(space.Id);
        var branch = branches.Find(branch => branch.FindPathInFolder(path) is not null);
        if (branch is null && space.ParentId is not null)
        {
            throw new InvalidRequestException($"This branch only contains the folder {branches[0].Folder}. Switch to the main branch for other pages.");
        }

        if (branch is not null && branch.IsReadOnly)
        {
            throw new InvalidRequestException($"{path} is read-only, because the branch {branch.Name} is protected. Use another branch to change it.");
        }
    }
}
