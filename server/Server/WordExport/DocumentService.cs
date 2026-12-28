using System.Text;
using Server.Accounts;
using Server.Files;
using Server.Notes;
using Server.Shared;
using Server.Spaces;

namespace Server.WordExport;

/// <summary>A Word document or template, with the file name for the download.</summary>
public sealed record WordFile(string FileName, byte[] Content);

public sealed class DocumentService(
    TemplateRepository templateRepository,
    NoteRepository noteRepository,
    FileRepository fileRepository,
    FileStore fileStore,
    SpaceAccess spaceAccess,
    Engine engine)
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private const int MaxFieldLength = 500;
    private const int MaxFileNameLength = 100;
    private const long MaxPictureSize = 50 * 1024 * 1024;
    private static readonly string[] PictureExtensions = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".svg"];

    public async Task<List<Template>> GetTemplatesAsync(Caller caller, string slug)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);

        return await templateRepository.GetTemplatesAsync(space.Team);
    }

    /// <summary>
    /// Exports the current version of a page. Without a template it uses the built-in
    /// one. <paramref name="fields"/> are values for the fields of the template.
    /// </summary>
    public async Task<WordFile> ExportAsync(
        Caller caller, string slug, string path, Guid? templateId, IReadOnlyDictionary<string, string> fields)
    {
        var space = await spaceAccess.RequireRoleAsync(caller, slug, Role.Reader);
        var note = await noteRepository.FindNoteAsync(space.Id, path);
        if (note is null)
        {
            throw new NotFoundException($"There is no page at {path}.");
        }

        var template = templateId is null ? null : await templateRepository.GetTemplateAsync(space.Team, templateId.Value);
        var allFields = await GetFieldsAsync(note, template, fields);

        var workFolder = Directory.CreateTempSubdirectory("export-").FullName;
        try
        {
            var spaceFolder = Path.Combine(workFolder, "space");
            var pageFile = Path.Combine(spaceFolder, path);
            await WritePageAsync(note, pageFile);
            await WritePicturesAsync(space.Id, note, spaceFolder);

            string? templateFile = null;
            if (template is not null)
            {
                templateFile = Path.Combine(workFolder, "template.docx");
                await File.WriteAllBytesAsync(templateFile, await templateRepository.GetTemplateContentAsync(template.Id));
            }

            var documentFile = Path.Combine(workFolder, "document.docx");
            await engine.ExportToWordAsync(spaceFolder, pageFile, templateFile, allFields, documentFile);

            return new WordFile($"{ToFileName(note.Title)} v{note.Version}.docx", await File.ReadAllBytesAsync(documentFile));
        }
        finally
        {
            Directory.Delete(workFolder, recursive: true);
        }
    }

    /// <summary>
    /// The entered values for the template's fields, and those that the server fills in.
    /// Other values are ignored, so that a request can't set the version, for example.
    /// </summary>
    private async Task<Dictionary<string, string>> GetFieldsAsync(Note note, Template? template, IReadOnlyDictionary<string, string> givenFields)
    {
        var fields = new Dictionary<string, string>();
        foreach (var (name, value) in givenFields)
        {
            var isInTemplate = template is not null && template.Fields.Contains(name);
            if (!isInTemplate)
            {
                continue;
            }

            if (value.Length > MaxFieldLength)
            {
                throw new InvalidRequestException($"A field can have at most {MaxFieldLength} characters.");
            }

            fields[name] = value;
        }

        // The newest version is first.
        var versions = await noteRepository.GetVersionsAsync(note.Id);
        fields["Version"] = note.Version.ToString();
        fields["Changed"] = note.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd");
        fields["Author"] = versions.FirstOrDefault()?.Author ?? "";

        return fields;
    }

    private static async Task WritePageAsync(Note note, string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, note.Text);
    }

    private async Task WritePicturesAsync(Guid spaceId, Note note, string spaceFolder)
    {
        var page = await engine.ReadPageAsync(note.Path, note.Text);
        foreach (var link in page.Links)
        {
            var extension = Path.GetExtension(link).ToLowerInvariant();
            if (!PictureExtensions.Contains(extension))
            {
                continue;
            }

            var picture = await fileRepository.FindFileAsync(spaceId, link);
            if (picture is null || picture.Size > MaxPictureSize)
            {
                continue;
            }

            await fileStore.CopyToFileAsync(picture.Hash, Path.Combine(spaceFolder, link));
        }
    }

    private static string ToFileName(string title)
    {
        const string forbiddenCharacters = "\\/:*?\"<>|";

        var name = new StringBuilder(title);
        for (var i = 0; i < name.Length; i++)
        {
            if (char.IsControl(name[i]) || forbiddenCharacters.Contains(name[i]))
            {
                name[i] = ' ';
            }
        }

        var trimmedName = name.ToString().Trim(' ', '.');
        if (trimmedName == "")
        {
            return "page";
        }

        return trimmedName.Length > MaxFileNameLength ? trimmedName[..MaxFileNameLength] : trimmedName;
    }
}
