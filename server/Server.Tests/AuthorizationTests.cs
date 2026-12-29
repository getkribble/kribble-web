using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Server.Tests;

/// <summary>Calls every endpoint of the server, so that new endpoints are covered too.</summary>
public sealed partial class AuthorizationTests(TestApp app) : IClassFixture<TestApp>
{
    private sealed record Endpoint(HttpMethod Method, string Route)
    {
        public override string ToString()
        {
            return $"{Method} {Route}";
        }
    }

    private static readonly string[] AnonymousEndpoints =
    [
        "POST /api/accounts",
        "POST /api/session",
        "DELETE /api/session",
        "GET /api/me",
        "GET /api/blocks",
        "GET /health",
        "POST /api/git/webhook",
        "GET /sites/{slug}/{**path}",
        "GET /api/shared/{secret}",
        "GET /api/shared/{secret}/notes/{**path}",
        "GET /api/shared/{secret}/files/{**path}",
    ];

    /// <summary>
    /// Has every property that an endpoint of a space or team requires, so that
    /// validation passes and the rights are checked.
    /// </summary>
    private static readonly object CompleteBody = new
    {
        text = "x",
        baseVersion = 1,
        from = "a.md",
        to = "b.md",
        email = "admin@example.com",
        role = "reader",
        name = "x",
        team = TestApp.Team,
        teamRole = "none",
        isOwner = false,
        folder = "",
        slug = "x",
        address = "https://example.com/x",
        path = "a.md",
        settings = new { title = "x" },
        isPublic = false,
        isMainReadOnly = false,
        commitMessage = "",
    };

    [Fact]
    public async Task Every_endpoint_needs_someone_who_is_signed_in()
    {
        var endpoints = GetProtectedEndpoints();
        Assert.True(endpoints.Count > 30);

        var visitor = app.CreateVisitor();
        foreach (var endpoint in endpoints)
        {
            var status = await visitor.GetStatus(endpoint.Method, FillInRoute(endpoint.Route, "x"), new { });
            Assert.True(status == 401, $"{endpoint} returned {status}.");
        }
    }

    [Fact]
    public async Task Every_endpoint_of_a_space_hides_it_from_others()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "text");
        var endpoints = GetProtectedEndpoints().FindAll(endpoint => endpoint.Route.Contains("{space}"));
        Assert.True(endpoints.Count > 20);

        var otherUser = await app.AddUser();
        foreach (var endpoint in endpoints)
        {
            var status = await otherUser.GetStatus(endpoint.Method, FillInRoute(endpoint.Route, space), CompleteBody);
            Assert.True(status == 404, $"{endpoint} returned {status}.");
        }

        Assert.Equal("text", await app.Admin.GetNoteText(space, "a.md"));
    }

    [Fact]
    public async Task Every_endpoint_of_a_team_hides_it_from_others()
    {
        var endpoints = GetProtectedEndpoints().FindAll(endpoint => endpoint.Route.Contains("{team}"));
        Assert.True(endpoints.Count > 5);

        var otherUser = await app.AddUser();
        foreach (var endpoint in endpoints)
        {
            var status = await otherUser.GetStatus(endpoint.Method, FillInRoute(endpoint.Route, space: "x"), CompleteBody);
            Assert.True(status == 404, $"{endpoint} returned {status}.");
        }
    }

    [Fact]
    public async Task An_incomplete_request_gets_a_400()
    {
        var space = await app.AddSpace();
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/comments?path=a.md", new { }));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, "/api/tokens", new { name = (string?)null, canWrite = true }));
    }

    private List<Endpoint> GetProtectedEndpoints()
    {
        var endpoints = new List<Endpoint>();
        var allEndpoints = app.Services.GetServices<EndpointDataSource>().SelectMany(source => source.Endpoints);
        foreach (var routeEndpoint in allEndpoints.OfType<RouteEndpoint>())
        {
            var route = "/" + routeEndpoint.RoutePattern.RawText!.TrimStart('/');

            // These return the web app, which is public.
            var isWebApp = route.Contains(":nonfile") || route is "/s/{**path}" or "/shared/{**path}";
            if (isWebApp)
            {
                continue;
            }

            var methods = routeEndpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [];
            foreach (var method in methods)
            {
                var endpoint = new Endpoint(new HttpMethod(method), route);
                if (!AnonymousEndpoints.Contains(endpoint.ToString()))
                {
                    endpoints.Add(endpoint);
                }
            }
        }

        return endpoints;
    }

    private static string FillInRoute(string route, string space)
    {
        var path = route.Contains("/files/") ? "_assets/x.png" : "a.md";
        var address = route
            .Replace("{space}", space)
            .Replace("{team}", TestApp.Team)
            .Replace("{version:int}", "1")
            .Replace("{**path}", path);

        address = RouteParameter.Replace(address, Guid.NewGuid().ToString());

        return address + "?path=a.md&name=x";
    }

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex RouteParameter { get; }
}
