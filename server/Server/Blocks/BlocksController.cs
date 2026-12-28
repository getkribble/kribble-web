using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Blocks;

public sealed class BlocksController(AddedBlocks addedBlocks) : ApiController
{
    /// <summary>The paths of all files, such as timeline/block.js, relative to this address.</summary>
    [HttpGet(AddedBlocks.Address)]
    [AllowAnonymous]
    public string[] GetFiles()
    {
        return addedBlocks.GetFiles();
    }
}
