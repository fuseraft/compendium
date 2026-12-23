---
title: Ingestion
description: Turn a folder of documents into draft concepts, from the CLI or the Web UI, and let the agent analyze a code repository.
---

Ingestion reads source files and writes one draft concept for each document, row, message or
diagram element it finds. It doesn't call a model: what it writes comes from the files.

## From the CLI

```bash
compendium ingest --source <file-or-dir> --bundle <path> [--type <ConceptType>] [--describe-images]
```

- `--source` is a file, or a directory that's read recursively.
- `--bundle` is the bundle to write into.
- `--type` is the concept type for everything this run writes. It defaults to `Document`, so
  concepts land in `documents/`; `--type System` puts them in `systems/`.
- `--describe-images` has the model describe each image. See [Describing images](#describing-images).

```text
$ compendium ingest --source ~/exports/wiki --bundle my-catalog
Processed 42 file(s): created 57 concept(s), refreshed 0 unreviewed import(s) in my-catalog
Skipped 3 unsupported file(s):
  - /home/me/exports/wiki/logo.png
  ...
```

A file in a format Compendium doesn't read is skipped. A file that fails to parse is reported
with its error, and the run carries on with the rest.

## What gets written

For each source file, Compendium:

1. picks the extractor for its extension (see [Supported formats](/compendium/reference/formats/));
2. copies the original into `references/`, so the concept's `sources` entry points at a file in
   the bundle. For an Outlook `.ost` mailbox it saves each message's text instead of the mailbox.
   A reference is never overwritten: an identical file is reused, and a changed one gets a new
   name such as `runbook-2.pdf`;
3. writes a concept per record into the type's folder, named from the record's title;
4. adds one **Ingestion** entry to `log.md` with what it created, refreshed and kept.

A concept from ingestion looks like this:

```markdown
---
type: Document
title: "Billing runbook"
description: "How the billing team handles failed payment runs."
tags: [imported, pdf]
status: draft
generated: { by: process:compendium-ingest/0.1, at: 2026-08-20T09:00:00Z }
sources:
  - id: ingest
    resource: /references/billing-runbook.pdf
    title: "billing-runbook.pdf"
---

# Overview

<the extracted text>
```

Formats with fields of their own (a spreadsheet row's columns, an email's sender and date) add
them to the frontmatter and list them under a `# Details` heading.

## Ingesting again

Run ingestion again when the sources change. For each concept name that already exists:

- If it's still an **unreviewed import** (a `draft` that ingestion wrote and nobody verified),
  Compendium refreshes it from the new source.
- Otherwise it's **kept unchanged**: someone reviewed it, or the agent, the API or a person wrote
  it. The run lists it, so you can compare it with the new copy in `references/` and update it
  by hand.

```text
Processed 1 file(s): created 0 concept(s), refreshed 1 unreviewed import(s) in my-catalog
Kept 1 reviewed or hand-written concept(s) unchanged:
  - systems/billing
```

## From the Web UI

The [Web UI](/compendium/guides/web-ui/)'s **Ingest** page writes into the bundle you're working in. Pick a
concept type (one the bundle already has, or a new one), then one of:

- **Upload Files**: send files from your browser, up to 200 MB each. They're ingested as one
  run, under their own names.
- **Local Directory**: a directory on the machine running the Web UI.
- **Repository Integration**: let the agent study a git repository. See below.

For uploads and directories, **Describe images with the model** does what `--describe-images`
does. It needs a model configured in **Settings**.

The result lists any concepts it kept unchanged. Then use **Reload Bundle to See New Concepts**.

## Describing images

An image has no text to extract, so on its own ingestion only records its format and size. To
make images searchable, have the [configured model](/compendium/reference/configuration/)
describe them: `--describe-images` on the CLI, or **Describe images with the model** on the Ingest
page. The model is asked what the image is, what it shows (a diagram's components and how they
connect, a chart's axes and trends, what's on a screenshot) and for any text in it, transcribed
exactly.

- Each image is sent to your model provider. Leave descriptions off for images that mustn't
  leave your network.
- The model needs to accept images. Images over 5 MB aren't sent; their concepts say so.
- The concept records who described it in `described_by` (for example `model:gpt-5`), and is a
  `draft` like everything ingestion writes, so a person checks the description before anyone
  relies on it.
- If the model can't be reached, the images are reported as failed and the run carries on with
  everything else; once one image fails that way, the rest aren't sent. Running ingestion again
  describes them.

## Repository analysis

**Repository Integration** works differently: it asks the agent, rather than an extractor, to
read a git repository and write concepts about it. It needs a [configured model](/compendium/reference/configuration/).

Compendium gives the agent the repository's layout, its README and the technology it detects. The
agent then reads source files with its file tools, searches the bundle to avoid duplicates, and
creates three to five concepts of the chosen type, linked to related ones. They're drafts like
everything else the agent writes.

For this run, the agent's file tools can read the repository as well as the bundle. They still
can't read anywhere else, or `.env` files and private keys. See [Security](/compendium/security/).

## Data maps

A CSV or Excel file with data-lineage columns (`Int Name`, `Record Type`, `SRC Column`,
`DST Column`) becomes one concept per integration rather than one per row. See [Data maps](/compendium/guides/data-maps/).
