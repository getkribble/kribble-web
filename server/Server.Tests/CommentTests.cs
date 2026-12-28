namespace Server.Tests;

public sealed class CommentTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Readers_comment_on_a_page_and_change_only_their_own_comments()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "text");
        var user = await app.AddUser();
        await app.SetMember(space, user, "reader");
        var comments = $"/api/spaces/{space}/comments";

        var response = await user.Post($"{comments}?path=a.md", new { text = "> text\n\nWhy?" });
        var id = response.GetText("id");
        await app.Admin.Post($"{comments}?path=a.md", new { text = "Because.", replyTo = id });

        // Only the author can change or delete a comment, but every reader can resolve it.
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Patch, $"{comments}/{id}?path=a.md", new { text = "mine now" }));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Delete, $"{comments}/{id}?path=a.md"));
        Assert.Equal(204, await app.Admin.GetStatus(HttpMethod.Patch, $"{comments}/{id}?path=a.md", new { resolved = true }));

        // Comments stay with a page that moves.
        await app.Admin.Post($"/api/spaces/{space}/move", new { from = "a.md", to = "b.md" });
        var movedComments = await user.Get($"{comments}?path=b.md");
        Assert.Equal(["> text\n\nWhy?", "Because."], movedComments.GetFromEach("text"));
        Assert.Equal([user.Name, "Admin"], movedComments.GetFromEach("author"));
        Assert.NotEqual("", movedComments.GetFromEach("resolvedAt")[0]);

        // Replies are deleted with the comment.
        await user.Delete($"{comments}/{id}?path=b.md");
        var remainingComments = await user.Get($"{comments}?path=b.md");
        Assert.Empty(remainingComments.EnumerateArray());
    }
}
