using Microsoft.AspNetCore.Mvc;
using Server.Shared;
using Server.Spaces;

namespace Server.Live;

[Route("api/spaces/{space}/live")]
public sealed class LiveController(SpaceAccess spaceAccess, NoteChangeListener noteChangeListener) : ApiController
{
    [HttpGet]
    public async Task<IResult> GetChanges(string space, CancellationToken cancellationToken)
    {
        var foundSpace = await spaceAccess.RequireRoleAsync(Caller, space, Role.Reader);
        var changes = noteChangeListener.SubscribeAsync(foundSpace.Id, cancellationToken);

        return TypedResults.ServerSentEvents(changes);
    }
}
