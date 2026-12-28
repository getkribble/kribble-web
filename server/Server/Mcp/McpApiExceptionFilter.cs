using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Server.Shared;

namespace Server.Mcp;

/// <summary>
/// Turns an <see cref="ApiException"/> of a tool into a result with its message for the
/// agent. For other exceptions, the MCP library returns a message without details.
/// </summary>
public static class McpApiExceptionFilter
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Wrap(
        McpRequestHandler<CallToolRequestParams, CallToolResult> callTool)
    {
        return async (request, cancellationToken) =>
        {
            try
            {
                return await callTool(request, cancellationToken);
            }
            catch (ApiException exception)
            {
                return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = exception.Message }] };
            }
        };
    }
}
