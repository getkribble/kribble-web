using Microsoft.AspNetCore.Mvc;
using Server.Shared;

namespace Server.Accounts;

/// <summary>Null SpaceIds allow all spaces. Without Days the token never expires.</summary>
public sealed record AddTokenRequest(string Name, bool CanWrite, Guid[]? SpaceIds = null, int? Days = null);

[Route("api/tokens")]
public sealed class TokensController(AccountService accountService) : ApiController
{
    [HttpGet]
    public Task<List<AccessToken>> GetTokens()
    {
        return accountService.GetTokensAsync(Caller);
    }

    /// <summary>Returns the token's secret, which can't be read again later.</summary>
    [HttpPost]
    public async Task<IActionResult> AddToken(AddTokenRequest request)
    {
        var token = await accountService.AddTokenAsync(Caller, request.Name, request.CanWrite, request.SpaceIds, request.Days);

        return Ok(new { Token = token });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> DeleteToken(Guid id)
    {
        await accountService.DeleteTokenAsync(Caller, id);

        return NoContent();
    }
}
