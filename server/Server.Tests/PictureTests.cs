using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Server.Files;

namespace Server.Tests;

public sealed class PictureTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task People_change_their_own_picture_and_administrators_that_of_the_organisation()
    {
        var user = await app.AddUser();
        var me = await user.Get("/api/me");
        var userId = me.GetProperty("user").GetText("userId");
        await user.Put("/api/me/picture", CreatePng(1));
        var pictures = await app.Admin.Get("/api/pictures");
        var userPicture = pictures.GetText(userId);
        Assert.Equal(CreatePng(1), await app.Admin.Download($"/api/pictures/{userPicture}"));

        Assert.Equal(403, await user.GetStatus(HttpMethod.Put, "/api/organisation", new { name = "Mine now" }));
        Assert.Equal(403, await user.GetStatus(HttpMethod.Put, "/api/organisation/picture", CreatePng(2)));
        await app.Admin.Put("/api/organisation", new { name = " Alma " });
        await app.Admin.Put("/api/organisation/picture", CreatePng(3));

        var visitor = app.CreateVisitor();
        var signInPage = await visitor.Get("/api/me");
        var organisation = signInPage.GetProperty("organisation");
        Assert.Equal("Alma", organisation.GetText("name"));
        Assert.Equal(200, await visitor.GetStatus(HttpMethod.Get, "/api/pictures/" + organisation.GetText("picture")));
        Assert.Equal(401, await visitor.GetStatus(HttpMethod.Get, $"/api/pictures/{userPicture}"));

        var cleanupWorker = app.Services.GetRequiredService<CleanupWorker>();
        await cleanupWorker.CleanUpAsync(trashRetention: TimeSpan.Zero, unusedFileRetention: TimeSpan.Zero);
        Assert.Equal(200, await user.GetStatus(HttpMethod.Get, $"/api/pictures/{userPicture}"));

        await user.Delete("/api/me/picture");
        Assert.Equal(404, await user.GetStatus(HttpMethod.Get, $"/api/pictures/{userPicture}"));
        var remainingPictures = await app.Admin.Get("/api/pictures");
        Assert.False(remainingPictures.TryGetProperty(userId, out _));
    }

    [Fact]
    public async Task Owners_change_the_picture_of_their_team()
    {
        var team = await app.AddTeam();
        var member = await app.AddTeamMember(team);
        var owner = await app.AddTeamMember(team, isOwner: true);
        var address = $"/api/teams/{team}/picture";
        Assert.Equal(403, await member.GetStatus(HttpMethod.Put, address, CreatePng(4)));
        Assert.Equal(403, await member.GetStatus(HttpMethod.Delete, address));
        Assert.Equal(400, await owner.GetStatus(HttpMethod.Put, address, "<svg/>"u8.ToArray()));
        await owner.Put(address, CreatePng(4));

        var cleanupWorker = app.Services.GetRequiredService<CleanupWorker>();
        await cleanupWorker.CleanUpAsync(trashRetention: TimeSpan.Zero, unusedFileRetention: TimeSpan.Zero);
        var changedTeam = await member.Get($"/api/teams/{team}");
        Assert.Equal(CreatePng(4), await member.Download("/api/pictures/" + changedTeam.GetText("picture")));

        await owner.Delete(address);
        var teamWithoutPicture = await member.Get($"/api/teams/{team}");
        Assert.Equal(JsonValueKind.Null, teamWithoutPicture.GetProperty("picture").ValueKind);
    }

    [Fact]
    public async Task Wrong_pictures_are_refused_and_other_files_are_not_found()
    {
        byte[] tooLargePicture = [.. CreatePng(1), .. new byte[1024 * 1024]];
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Put, "/api/me/picture", "<svg onload='evil()'/>"u8.ToArray()));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Put, "/api/me/picture", tooLargePicture));

        // Files of a space can't be read as pictures, because that would bypass the rights of the space.
        var space = await app.AddSpace();
        await app.Admin.Post($"/api/spaces/{space}/files/_assets/secret.png", CreatePng(9));
        var hash = Convert.ToHexStringLower(SHA256.HashData(CreatePng(9)));
        var otherUser = await app.AddUser();
        Assert.Equal(404, await otherUser.GetStatus(HttpMethod.Get, $"/api/pictures/{hash}"));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, "/api/pictures/..%2F..%2Fsettings"));
    }

    /// <summary>The start of a PNG file. The last byte makes the contents unique.</summary>
    private static byte[] CreatePng(byte lastByte)
    {
        return [0x89, .. "PNG\r\n\u001a\n"u8, 0, 0, 0, 13, lastByte];
    }
}
