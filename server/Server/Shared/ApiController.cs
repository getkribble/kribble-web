using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Server.Accounts;

namespace Server.Shared;

/// <summary>
/// The base of all API controllers. Actions require a signed-in user, unless they have <c>[AllowAnonymous]</c>.
/// Controllers only translate between HTTP and the services; the services check the rights.
/// </summary>
[ApiController]
[Authorize]
public abstract class ApiController : ControllerBase
{
    protected Caller Caller => HttpContext.FindCaller() ?? throw new UnauthorizedException();
}
