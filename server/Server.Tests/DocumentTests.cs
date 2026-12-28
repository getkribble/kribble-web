using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Server.Tests;

public sealed partial class DocumentTests(TestApp app) : IClassFixture<TestApp>
{
    private const string Templates = $"/api/teams/{TestApp.Team}/templates";
    private const string DocumentPart = "word/document.xml";
    private const string HeaderPart = "word/header1.xml";

    [Fact]
    public async Task A_page_becomes_a_word_document_with_its_pictures()
    {
        var space = await app.AddSpace();
        var picture = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
        await app.Admin.Post($"/api/spaces/{space}/files/guides/_assets/dot.png", picture);
        await app.Admin.SaveNote(space, "guides/a.md", "# Kézikönyv: 1/2\n\nÁrvíztűrő.\n\n![Dot](_assets/dot.png)\n\n```diagram\nA -> B\n```");

        using var response = await app.Admin.Send(HttpMethod.Post, $"/api/spaces/{space}/export/guides/a.md", new { });
        Assert.Equal("Kézikönyv  1 2 v1.docx", response.Content.Headers.ContentDisposition!.FileNameStar);

        var document = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Árvíztűrő.", ReadText(document, DocumentPart));
        Assert.Contains("Kézikönyv: 1/2", ReadText(document, HeaderPart));

        // The picture and the diagram.
        using var zip = new ZipArchive(new MemoryStream(document));
        Assert.Equal(2, zip.Entries.Count(entry => entry.FullName.StartsWith("word/media/")));
    }

    [Fact]
    public async Task A_template_gets_its_values_from_the_page_the_server_and_the_user()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "a.md", "---\ndocument number: QP-12\n---\n# One");
        await app.Admin.SaveNote(space, "a.md", "---\ndocument number: QP-12\n---\n# Two", baseVersion: 1);
        var template = await CreateTemplate("No {{Document number}} v{{Version}} by {{Author}} for {{Client}}{{Class}}.");
        Assert.Equal(204, await app.Admin.GetStatus(HttpMethod.Post, $"{Templates}?name=ISO", template));

        Assert.Equal(204, await app.Admin.GetStatus(HttpMethod.Post, $"{Templates}?name=ISO", template));
        var templates = await app.Admin.Get(Templates);
        var savedTemplate = Assert.Single(templates.EnumerateArray(), item => item.GetText("name") == "ISO");
        var fields = savedTemplate.GetProperty("fields").EnumerateArray().Select(field => field.GetString());
        Assert.Equal(["Document number", "Client", "Class"], fields);

        // The version can't be set by a request, in any spelling.
        var id = savedTemplate.GetText("id");
        var givenFields = new Dictionary<string, string> { ["Client"] = "Bank & Co", ["Version"] = "99", ["version"] = "98" };
        var document = await Download(app.Admin, HttpMethod.Post, $"/api/spaces/{space}/export/a.md", new { template = id, fields = givenFields });
        Assert.Contains("No QP-12 v2 by Admin for Bank &amp; Co.", ReadText(document, DocumentPart));

        Assert.Equal(template, await Download(app.Admin, HttpMethod.Get, $"{Templates}/{id}"));
        Assert.Equal(204, await app.Admin.GetStatus(HttpMethod.Delete, $"{Templates}/{id}"));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/export/a.md", new { template = id }));
    }

    [Fact]
    public async Task Templates_belong_to_a_team_and_only_its_owners_change_them()
    {
        var team = await app.AddTeam();
        var space = await app.AddSpace(team);
        var owner = await app.AddTeamMember(team, isOwner: true);
        var member = await app.AddTeamMember(team);
        var file = await CreateTemplate("");
        Assert.Equal(204, await owner.GetStatus(HttpMethod.Post, $"/api/teams/{team}/templates?name=Ours", file));
        Assert.Equal(403, await member.GetStatus(HttpMethod.Post, $"/api/teams/{team}/templates?name=Mine", file));
        Assert.Equal(403, await member.GetStatus(HttpMethod.Get, $"/api/teams/{team}/templates"));

        var guest = await app.AddUser();
        await app.SetMember(space, guest, "reader");
        await owner.SaveNote(space, "a.md", "text");
        var template = Assert.Single((await guest.Get($"/api/spaces/{space}/templates")).EnumerateArray());
        var id = template.GetText("id");
        Assert.Equal("Ours", template.GetText("name"));
        Assert.Equal(200, await guest.GetStatus(HttpMethod.Post, $"/api/spaces/{space}/export/a.md", new { template = id }));
        Assert.Equal(404, await guest.GetStatus(HttpMethod.Get, $"/api/teams/{team}/templates/{id}"));

        var otherTeam = await app.AddTeam();
        var otherSpace = await app.AddSpace(otherTeam);
        await app.Admin.SaveNote(otherSpace, "a.md", "text");
        Assert.Empty((await app.Admin.Get($"/api/spaces/{otherSpace}/templates")).EnumerateArray());
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Post, $"/api/spaces/{otherSpace}/export/a.md", new { template = id }));
        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, $"/api/teams/{otherTeam}/templates/{id}"));
        await app.Admin.Delete($"/api/teams/{otherTeam}/templates/{id}");
        Assert.Equal(204, await app.Admin.GetStatus(HttpMethod.Post, $"/api/teams/{otherTeam}/templates?name=Ours", file));
        Assert.Equal(id, Assert.Single((await owner.Get($"/api/teams/{team}/templates")).EnumerateArray()).GetText("id"));
    }

    [Fact]
    public async Task Bad_templates_are_refused()
    {
        var template = await CreateTemplate("");
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"{Templates}?name=x", "no document"u8.ToArray()));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, $"{Templates}?name=%20", template));
    }

    private static async Task<byte[]> Download(TestUser user, HttpMethod method, string address, object? body = null)
    {
        using var response = await user.Send(method, address, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private async Task<byte[]> CreateTemplate(string paragraph)
    {
        using var template = new MemoryStream();
        template.Write(await Download(app.Admin, HttpMethod.Get, "/api/templates/built-in"));

        using (var zip = new ZipArchive(template, ZipArchiveMode.Update, leaveOpen: true))
        {
            var xml = ReadPart(zip, DocumentPart);
            var changedXml = xml.Replace("<w:sectPr>", $"<w:p><w:r><w:t>{paragraph}</w:t></w:r></w:p><w:sectPr>");

            zip.GetEntry(DocumentPart)!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(DocumentPart).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(changedXml);
        }

        return template.ToArray();
    }

    private static string ReadPart(ZipArchive document, string part)
    {
        using var reader = new StreamReader(document.GetEntry(part)!.Open());

        return reader.ReadToEnd();
    }

    private static string ReadText(byte[] document, string part)
    {
        using var zip = new ZipArchive(new MemoryStream(document));

        return XmlTag.Replace(ReadPart(zip, part), " ");
    }

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex XmlTag { get; }
}
