using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Server.Blocks;
using Server.Ldap;
using Server.Pictures;
using Server.Shared;

namespace Server.Accounts;

public sealed record RegisterRequest(string Email, string Name, string Password, string? Invite = null);

/// <summary>Email can also be a login name from an LDAP directory.</summary>
public sealed record SignInRequest(string Email, string Password);

public sealed record ChangePasswordRequest(string Current, string Next);

public sealed record AddAdministratorRequest(string Email);

[Route("api")]
public sealed class AccountsController(
    AccountService accountService, PictureService pictureService, LdapDirectories ldapDirectories,
    AddedBlocks addedBlocks) : ApiController
{
    public const string SignInRateLimit = "sign-in";

    [HttpPost("accounts")]
    [AllowAnonymous]
    [EnableRateLimiting(SignInRateLimit)]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var user = await accountService.RegisterAsync(request.Email, request.Name, request.Password, request.Invite);
        var session = await accountService.StartSessionAsync(user.Id);
        SetSessionCookie(session);

        return Ok(new { user.Name, user.Email, user.IsAdmin });
    }

    [HttpPost("session")]
    [AllowAnonymous]
    [EnableRateLimiting(SignInRateLimit)]
    public async Task<IActionResult> SignIn(SignInRequest request)
    {
        var session = await accountService.SignInAsync(request.Email, request.Password);
        SetSessionCookie(session);

        return NoContent();
    }

    [HttpDelete("session")]
    [AllowAnonymous]
    public async Task<IActionResult> EndSession()
    {
        var session = Request.Cookies[CallerAuthenticationHandler.SessionCookieName];
        if (session is not null)
        {
            await accountService.EndSessionAsync(session);
        }

        Response.Cookies.Delete(CallerAuthenticationHandler.SessionCookieName);

        return NoContent();
    }

    /// <summary>Also works without signing in. User is null then.</summary>
    [HttpGet("me")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMe()
    {
        var caller = HttpContext.FindCaller();
        var organisation = await pictureService.GetOrganisationAsync();
        var isNew = caller is null && !await accountService.HasUsersAsync();

        return Ok(new
        {
            Product = Product.Current.Name,
            Organisation = organisation,
            User = caller is null ? null : new { caller.UserId, caller.Name, caller.Email, caller.IsAdmin },
            HasDirectory = ldapDirectories.All.Count > 0,
            IsNew = isNew,
            Blocks = addedBlocks.All,
        });
    }

    [HttpPut("me/password")]
    [EnableRateLimiting(SignInRateLimit)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        await accountService.ChangePasswordAsync(Caller, request.Current, request.Next);

        return NoContent();
    }

    [HttpGet("administrators")]
    public async Task<IActionResult> GetAdministrators()
    {
        var administrators = await accountService.GetAdministratorsAsync(Caller);

        return Ok(administrators);
    }

    [HttpPost("administrators")]
    public async Task<IActionResult> AddAdministrator(AddAdministratorRequest request)
    {
        await accountService.AddAdministratorAsync(Caller, request.Email);

        return NoContent();
    }

    [HttpDelete("administrators/{userId:guid}")]
    public async Task<IActionResult> DeleteAdministrator(Guid userId)
    {
        await accountService.DeleteAdministratorAsync(Caller, userId);

        return NoContent();
    }

    private void SetSessionCookie(string session)
    {
        Response.Cookies.Append(CallerAuthenticationHandler.SessionCookieName, session, new CookieOptions
        {
            HttpOnly = true,
            Secure = Request.IsHttps,
            // Browsers don't send it with requests from other websites, so forms need no other CSRF protection.
            SameSite = SameSiteMode.Strict,
            MaxAge = AccountService.SessionLifetime,
        });
    }
}
