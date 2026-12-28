using System.IO.Compression;
using System.Text.Json;

namespace Server.Tests;

public sealed class ArchiveTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly byte[] Picture = [1, 2, 3];

    [Fact]
    public async Task An_exported_space_can_be_imported_unchanged()
    {
        var space = await app.AddSpace();
        await app.Admin.Post($"/api/spaces/{space}/files/_assets/p.png", Picture);
        await app.Admin.SaveNote(space, "a.md", "# A\n\n[b](guides/b.md)");
        await app.Admin.SaveNote(space, "guides/b.md", "---\norder: 2\n---\n\n# Bé\n\n![p](../_assets/p.png)");

        var wholeSpace = await Export(space, folder: "");
        Assert.Equal(["_assets/p.png", "a.md", "guides/b.md"], wholeSpace.Keys.Order(StringComparer.Ordinal));

        // The picture is in another folder, but a page in this folder uses it.
        var guides = await Export(space, folder: "guides");
        Assert.Equal(["_assets/p.png", "guides/b.md"], guides.Keys.Order(StringComparer.Ordinal));

        var otherSpace = await app.AddSpace();
        var result = await Import(otherSpace, "all.zip", CreateZip(wholeSpace));
        Assert.Equal(2, result.GetNumber("pages"));
        Assert.Equal(1, result.GetNumber("files"));
        Assert.Equal(0, result.GetNumber("leftOut"));
        Assert.Equal(0, result.GetNumber("problems"));
        Assert.Equal(await app.Admin.GetNoteText(space, "guides/b.md"), await app.Admin.GetNoteText(otherSpace, "guides/b.md"));
        Assert.Equal(Picture, await app.Admin.Download($"/api/spaces/{otherSpace}/files/_assets/p.png"));
    }

    [Fact]
    public async Task An_import_never_changes_what_is_there()
    {
        var space = await app.AddSpace();
        await app.Admin.SaveNote(space, "in/plan.md", "# Mine");

        var page = await Import(space, "Plan.md", "text"u8.ToArray(), "in");
        Assert.Equal("in/Plan 2.md", page.GetText("path"));
        Assert.Equal("# Plan\n\ntext\n", await app.Admin.GetNoteText(space, "in/Plan 2.md"));

        var zip = CreateZip(new Dictionary<string, byte[]>
        {
            ["Plan.md"] = "# P\n\n[o](o.md)"u8.ToArray(),
            ["o.md"] = "# O"u8.ToArray(),
            ["code.js"] = Picture,
        });
        var firstImport = await Import(space, "x.zip", zip, "in");
        Assert.Equal("in/Imported", firstImport.GetText("path"));
        Assert.Equal(1, firstImport.GetNumber("leftOut"));
        var secondImport = await Import(space, "x.zip", zip, "in");
        Assert.Equal("in/Imported 2", secondImport.GetText("path"));

        Assert.Equal("# Mine", await app.Admin.GetNoteText(space, "in/plan.md"));
    }

    [Fact]
    public async Task Bad_files_and_people_without_access_are_refused()
    {
        var space = await app.AddSpace();
        var address = $"/api/spaces/{space}/archive";
        var zipWithoutPages = CreateZip(new Dictionary<string, byte[]> { ["a.txt"] = Picture });
        var zipWithWrongPath = CreateZip(new Dictionary<string, byte[]> { ["../a.md"] = Picture });
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, address + "?name=x.zip", Picture));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, address + "?name=x.zip", zipWithoutPages));
        Assert.Equal(400, await app.Admin.GetStatus(HttpMethod.Post, address + "?name=x.zip", zipWithWrongPath));

        Assert.Equal(404, await app.Admin.GetStatus(HttpMethod.Get, address));

        await app.Admin.SaveNote(space, "a.md", "# A");
        var otherUser = await app.AddUser();
        Assert.Equal(404, await otherUser.GetStatus(HttpMethod.Get, address));
        Assert.Equal(404, await otherUser.GetStatus(HttpMethod.Post, address + "?name=b.md", Picture));
    }

    private Task<JsonElement> Import(string space, string fileName, byte[] file, string folder = "")
    {
        return app.Admin.Post($"/api/spaces/{space}/archive?name={fileName}&folder={folder}", file);
    }

    private async Task<Dictionary<string, byte[]>> Export(string space, string folder)
    {
        using var response = await app.Admin.Send(HttpMethod.Get, $"/api/spaces/{space}/archive?folder={folder}");
        Assert.Equal(200, (int)response.StatusCode);
        using var zip = new ZipArchive(await response.Content.ReadAsStreamAsync(TestContext.Current.CancellationToken));

        var files = new Dictionary<string, byte[]>();
        foreach (var entry in zip.Entries)
        {
            using var content = new MemoryStream();
            using var source = entry.Open();
            source.CopyTo(content);
            files[entry.FullName] = content.ToArray();
        }

        return files;
    }

    private static byte[] CreateZip(Dictionary<string, byte[]> files)
    {
        using var zipFile = new MemoryStream();
        using (var zip = new ZipArchive(zipFile, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in files)
            {
                using var entry = zip.CreateEntry(path).Open();
                entry.Write(content);
            }
        }

        return zipFile.ToArray();
    }
}
