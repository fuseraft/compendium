---
title: Supported formats
description: The file types ingestion reads, and what each one becomes.
---

Ingestion picks an extractor by file extension, regardless of case. Files with any other extension
are skipped and listed at the end of the run. Files over 200 MB are reported as failed and not
read.

| Extension | Format | One concept per | Title | Extra fields |
|-----------|--------|-----------------|-------|--------------|
| `.txt` | Plain text | file | file name | |
| `.md` | Markdown | file | the frontmatter `title`, else the file name | |
| `.pdf` | PDF | file | file name | |
| `.docx` | Word | file | file name | |
| `.pptx` | PowerPoint | file | file name | `slide_count` |
| `.html`, `.htm` | Web page | file | the page's `<title>`, else the file name | |
| `.json` | JSON | element of a top-level array, otherwise file | its `title`, `name` or `id`, else the file name | the object's scalar values |
| `.xml` | XML | child element, when the root holds repeated children of one name; otherwise file | its `title`, `name` or `id` child, else the file name | the element's attributes and simple children |
| `.csv` | CSV | row, or integration for a [data map](/compendium/guides/data-maps/) | the `Name` or `Title` column | the row's columns |
| `.xlsx` | Excel | row of each worksheet (header in the first row), or integration for a data map | the `Name` or `Title` column | the row's columns |
| `.eml` | Email | message | subject | `from`, `to`, `date` |
| `.msg` | Outlook message | message | subject | `from`, `to`, `date` |
| `.ost` | Outlook mailbox | message, across every folder | subject | `from`, `to`, `date` |
| `.drawio` | draw.io | diagram page | page name | `shape_count`, `connector_count` |
| `.vsdx` | Visio | page | page name | `shape_count`, `connector_count` |
| `.archimate` | Archi model | ArchiMate element | element name | `archimate_type`, `layer`, `relationship_count` |
| `.png`, `.jpg`, `.jpeg`, `.gif`, `.webp` | Image | file | file name | `image_format`, `width`, `height`, and `described_by` when described |

## Notes

- **Word** documents give their paragraphs in order, and their tables as markdown tables with
  the first row as the header.
- **PowerPoint** decks give each slide, in the order the deck shows them, under a
  `## Slide 3: <title>` heading, followed by its speaker notes.
- **Web pages** give their readable text: headings, paragraphs, lists, code, and tables as
  markdown tables. Scripts,
  styles and the page's `<nav>` and `<footer>` are left out.
- **Images** are recognized by their contents, so a file named `.png` that isn't an image fails.
  On its own, ingestion records the format and size, and the concept has no description. With
  [image descriptions](/compendium/guides/ingestion/#describing-images) on, the model's
  description becomes the concept's text.
- **CSV** files are split on commas only; a file using semicolons or tabs reads as one column.
  Quoted fields can hold commas, line breaks and doubled quotes (`""`). A short row's missing
  fields are empty, and a stray quote in an unquoted field is kept as text. A quoted field that's
  never closed fails the file, naming the line, rather than swallowing the rows after it.
- **Markdown** that already has OKF frontmatter keeps its title, and its frontmatter is dropped
  from the text: the new concept gets fresh frontmatter from ingestion.
- **PDF** text comes from the text layer, page by page. A scanned PDF with no text layer gives an
  empty concept, since there's no OCR.
- **Diagrams** become text listing each shape and what it connects to, so the agent can answer
  "what talks to what". draw.io files can be compressed or plain XML.
- **ArchiMate** elements carry the relationships they take part in. Relationships and views
  aren't concepts of their own.
- **Outlook mailboxes** are large, so each message's text is saved in `references/` instead of a
  copy of the `.ost`. An unreadable message is skipped and the rest are read.
- A title that would give two concepts the same file name in one run gets a number on the end.

## Less tested

Every extractor has unit tests, but a few were built from each format's public documentation
without a real file from the producing application to check against:

- compressed `.drawio` files (draw.io's default save format; uncompressed files are verified);
- `.archimate` models exported by Archi;
- `.msg` and `.ost` files.

If one of these gives odd concepts, that's the first place to look. Please
[open an issue](https://github.com/fuseraft/compendium/issues/new/choose) with a sample you can share.

Archi's native `.archimate` format is supported; the Open Group exchange format isn't.

To add a format, implement `IDocumentExtractor` in `src/Compendium.Ingest/Extractors/` and
register its extension in `IngestionPipeline`. See
[CONTRIBUTING.md](https://github.com/fuseraft/compendium/blob/main/CONTRIBUTING.md).
