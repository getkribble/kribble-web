using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Server.Accounts;

/// <summary>Authenticates a request by its session cookie, or by an access token in the Authorization header.</summary>
public sealed class CallerAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    AccountRepository accountRepository) : AuthenticationHandler<AuthenticationSchemeOptions>(options, loggerFactory, encoder)
{
    public const string SchemeName = "account";
    public const string SessionCookieName = "session";
    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var caller = await FindCallerAsync();
        if (caller is null)
        {
            return AuthenticateResult.NoResult();
        }

        Context.SetCaller(caller);
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, caller.Name)], Scheme.Name);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);

        return AuthenticateResult.Success(ticket);
    }

    private async Task<Caller?> FindCallerAsync()
    {
        var authorization = Request.Headers.Authorization.ToString();
        if (authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var token = authorization[BearerPrefix.Length..].Trim();

            return await accountRepository.FindCallerByTokenAsync(token);
        }

        var session = Request.Cookies[SessionCookieName];
        if (session is null)
        {
            return null;
        }

        var user = await accountRepository.FindUserBySessionAsync(session);
        if (user is null)
        {
            return null;
        }

        return new Caller(user.Id, user.Name, user.Email, user.IsAdmin);
    }
}

public static class HttpContextExtensions
{
    public static void SetCaller(this HttpContext httpContext, Caller caller)
    {
        httpContext.Items[typeof(Caller)] = caller;
    }

    public static Caller? FindCaller(this HttpContext httpContext)
    {
        return httpContext.Items[typeof(Caller)] as Caller;
    }
}
