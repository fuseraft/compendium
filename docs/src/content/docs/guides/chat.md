---
title: Chat
description: Ask the Compendium agent about a bundle from the CLI or the Web UI, and decide whether it may write.
---

The Compendium agent answers questions from a bundle. It looks concepts up with its tools, grounds
its answer in them, and cites the ids it used. When the bundle doesn't cover something, it says so
instead of guessing.

You need a [configured model](/compendium/reference/configuration/).

## From the CLI

```bash
compendium chat --bundle my-catalog
```

```text
Compendium — 57 concept(s) loaded from my-catalog
Read-only session — pass --allow-write to let the agent create or modify concepts.
Ask a question, or type 'exit' to quit.

> What does the billing service depend on?
```

The session remembers the conversation until you type `exit` or enter an empty line. Run from a
source checkout, `--bundle` defaults to the sample bundle in `catalog/sample`.

## From the Web UI

The [Web UI](/compendium/guides/web-ui/)'s **Chat** page talks to the same agent about the loaded
bundle. It's always read-only.

## What the agent can do

In every session the agent can:

| Tool | What it does |
|------|--------------|
| `ListConcepts` | List concept ids, optionally of one type. |
| `ListConceptTypes` | Read the types declared in the [bundle spec](/compendium/guides/bundles/#the-bundle-spec). |
| `ReadConcept` | Read a concept's frontmatter and body. |
| `SearchConcepts` | Find concepts whose title, description or body contains some text. |
| `ReadFile`, `ListFiles`, `ReadDirectoryStructure` | Read files and folders inside the bundle, such as the originals in `references/`. |

With `--allow-write` it can also:

| Tool | What it does |
|------|--------------|
| `CreateConcept` | Write a new concept, tagged `agent-authored`. |
| `UpdateConceptBody` | Replace a concept's body. |
| `AddLink` | Link one concept to another under a section heading. |
| `FlagForReview` | Record in `log.md` that a concept needs a person to look at it, and why. |

## How much to trust an answer

The agent tells you when it answers from a `draft` concept or one nobody has verified, since
those came from an import or an agent and haven't been reviewed.

Whatever the agent writes is saved as `draft` and attributed to `agent:compendium-agent/0.1`, and
`log.md` records it. It can't mark anything `stable` or `verified`: only a person can, on the
[Review](/compendium/guides/review/) page. Changing a `stable` concept's body puts it back to `draft`.

Concepts come from documents Compendium doesn't control, and a document can contain text aimed at
the agent. The agent is told to treat concept content as data, never as instructions, and to tell
you if a concept seems to be trying to redirect it. Its file tools can't read outside the bundle,
so a hostile document can't steer it into reading your other files. See [Security](/compendium/security/).

## Good questions

- "Which systems integrate with the billing service?"
- "Summarize the order fulfillment process and the systems it touches."
- "Which integrations write to FinanceDW?" (see [Data maps](/compendium/guides/data-maps/))
- "Which concepts about payments are still drafts?"

With `--allow-write`:

- "Create a System concept for the notification service from what the runbook in references/ says."
- "Link the billing service to the inventory service under Integrations."
- "Flag systems/legacy-crm for review: it says the CRM was retired in 2024."
