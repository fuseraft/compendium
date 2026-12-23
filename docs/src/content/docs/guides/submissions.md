---
title: Submissions
description: Let contributors offer knowledge, and let reviewers decide on each part of it.
---

Added in v0.3.0. A submission is how someone offers knowledge to a bundle without changing it. A
reviewer reads it and decides on each part on its own: what becomes a concept, what changes one,
what links two, what stays on record, and what's turned down. The submitter sees every decision and
the reason for it.

## Submitting

**Submissions → Submit something** (or `/submit`) needs the Contributor role in the bundle. There
are three ways in:

- **Write**: one or more items, each a title and some markdown.
- **Upload files**: each file is read the way [ingestion](/compendium/guides/ingestion/) reads it,
  into one item per record (a spreadsheet's rows, a mailbox's messages). Edit or remove items
  before you submit. The files themselves aren't kept.
- **A form** the bundle defines (below). The answers become one item.

Add a note for the reviewer if it helps. Submitting changes nothing in the bundle.

## Deciding

A reviewer opens a submission from **Submissions**, which lists what's waiting. For each item the
page shows the concepts most like it, from the bundle's own [search](/compendium/guides/chat/#how-search-ranks),
so a duplicate is easy to spot, and suggests a type from them. These are only suggestions.

For each item, choose one:

| Decision | What happens |
|----------|--------------|
| **Accept as a new concept** | Pick the type, title and description, and edit the text. The concept is written as the submitter's work (`generated.by`) and approved by you (`verified`), so it's `stable` right away. |
| **Accept as a change to a concept** | Pick the concept; its text and the item's are put together for you to edit into the new text. |
| **Accept as a link** | Link one concept to another under a heading. |
| **Keep on record** | Nothing in the bundle changes. The item stays in the submission, and `log.md` records that you kept it. Use it for something worth keeping that isn't knowledge for the catalog. |
| **Ask for changes** | Say what's needed. The submitter revises the item, and it waits for review again. |
| **Reject** | Say why. |

A change or a link to a concept that was approved keeps it approved, by you. One that was a
`draft` stays a draft, since approving it would approve whatever else in it nobody reviewed yet.

With sign-in on, nobody decides on their own submission. A contributor sees only their own
submissions; a reviewer sees everyone's. The submitter and the reviewers can write to each other
under **Messages**, and the submitter can withdraw a submission until it's decided.

Submissions are kept in `.compendium/submissions/`, one JSON file each. With
[history](/compendium/guides/review/#history) on, each submission and each decision is a commit.

## Forms

A bundle can define forms for the kinds of knowledge it collects, one JSON file each in
`.compendium/forms/`. The file name is the form's id. Anyone who can submit to the bundle sees its
forms; a link to `/submit?form=<id>` opens one directly.

```json
{
  "title": "Report an incident",
  "description": "What happened, so the runbooks can catch up.",
  "type": "Incident",
  "title_field": "summary",
  "fields": [
    { "name": "summary", "label": "Summary", "required": true },
    { "name": "severity", "label": "Severity", "kind": "select", "options": ["low", "medium", "high"], "required": true },
    { "name": "date", "label": "When", "kind": "date" },
    { "name": "details", "label": "What happened", "kind": "textarea", "help": "Steps, systems, people involved." }
  ],
  "template": "**Severity:** {{severity}} · **When:** {{date}}\n\n{{details}}"
}
```

| Field | What it does |
|-------|--------------|
| `title`, `description` | Shown on the form. |
| `type` | The type a reviewer is offered for a new concept made from it. |
| `fields` | Each has a `name`, and optionally a `label`, a `kind` (`text`, `textarea`, `select` with `options`, or `date`), `required` and `help`. |
| `title_field` | The field whose answer titles the item; the first field if not set. |
| `template` | Markdown for the item, with `{{name}}` for each answer. Without one, each answer is a line of its own. |

A form file that isn't valid JSON, or has no fields, isn't offered.

The API has the same: see [Submissions](/compendium/reference/api/#submissions).
