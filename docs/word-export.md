---
description: Export pages as Word documents, using your organisation's template
order: 5
---

# Word export

You can export any page as a Word document, for example to send it to someone without an account. Choose **Export to Word** in the **···** menu of the page.

By default, the document has a neutral design. To use your organisation's logo, header and styles, add a template.

## Add a template

1. Take a Word document or template (`.docx` or `.dotx`) that has the design you want.
2. Insert [placeholders](#placeholders) where the title, content and other details of the page should appear. They work in body text, tables, text boxes, headers and footers.
3. As a team owner, upload the file in **Team settings → Word templates**.

The template is then available to everyone who can read a page of the team.

Templates with macros or linked images are rejected. Embed images in the document instead.

## Placeholders

| Placeholder | Content |
| --- | --- |
| `{{Title}}` | Title of the page |
| `{{Description}}` | The `description` setting of the page |
| `{{Content}}` | Content of the page. Must be in a separate paragraph. If it is missing, the content is added at the end of the document |
| `{{Contents}}` | Table of contents. You can also use Word's own table of contents |
| `{{Version}}` | Version number from the page history |
| `{{Changed}}` | Date of that version |
| `{{Author}}` | Person who saved that version |
| `{{Date}}` | Current date |

> [!NOTE]
> The version number counts saves and doesn't indicate that a page was approved. Use a custom field to document approvals.

### Custom fields

Any other placeholder, such as `{{Client}}`, is a custom field. Kribble asks for its value when you export a page.

To set a value permanently, add it to the settings of the page:

```
---
document number: QP-12
classification: Internal
---

# Backup policy
```

## Styles

The document uses the styles of the template:

| Element | Style |
| --- | --- |
| Headings | *Heading 1*, *Heading 2* and so on, including their numbering |
| Text | *Title*, *Subtitle*, *Hyperlink*, *TOC 1* |
| Tables | *Page Table*, *Page Table Text* |
| Code | *Page Code*, and the character style *Page Code Text* |
| Other elements | *Page List*, *Page Block Title*, *Page Picture*, *Page Divider* |

Styles that start with *Page* are optional. Define them in the template to change the appearance of the element.

## Differences from the page

Some content is displayed differently in a document:

| Page | Document |
| --- | --- |
| Tabs | All tabs, one below the other, with their titles |
| Steps | Numbered sections |
| Details | Always expanded |
| Diagrams, charts, images | Images |
| Videos and attachments | File name only |
| External links and links within the page | Links |
| Links to other pages | Plain text |

## Update the table of contents

When you open a document that has a table of contents, Word asks whether to update its fields. Confirm this to calculate the page numbers, then save the document.

## Create a PDF

Open the exported document in Word and save it as PDF.

## Export from the command line

The [command line](command-line.md) can export markdown files without a server:

```sh
kribble export quality.md quality.docx --template iso.docx --field "Client=Alma Bank"
```

`kribble template plain.docx` saves the default template, which you can use as a starting point.
