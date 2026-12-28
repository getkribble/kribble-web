namespace Server.Shared;

/// <summary>
/// A request that can't be done. The message is shown to the user.
/// <see cref="ApiExceptionHandler"/> turns it into a response with this status.
/// </summary>
public abstract class ApiException(string message, int statusCode) : Exception(message)
{
    public int StatusCode => statusCode;
}

public sealed class InvalidRequestException(string message) : ApiException(message, StatusCodes.Status400BadRequest);

public sealed class UnauthorizedException(string message = "Sign in first.") : ApiException(message, StatusCodes.Status401Unauthorized);

public sealed class ForbiddenException(string message) : ApiException(message, StatusCodes.Status403Forbidden);

public sealed class NotFoundException(string message) : ApiException(message, StatusCodes.Status404NotFound);

public sealed class ConflictException(string message) : ApiException(message, StatusCodes.Status409Conflict);
