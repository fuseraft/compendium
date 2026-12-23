---
title: Review
description: Promote drafts to stable, delete what's wrong, and keep the catalog honest with git.
---

Everything ingestion and the agent write is a `draft`. Review is how a draft becomes knowledge
people can rely on: someone reads it and either approves it or removes it.

## In the Web UI

**Review** lists every `draft` in the bundle you're working in, with its type, description and who generated
it. For each one:

- **Approve** sets `status: stable` and adds `verified: { by: user:web-ui, at: … }`.
- **View** opens the concept with its sources. A draft's page has a **Review Required** panel
  where you can also **Mark as Stable** or **Delete** it.
- **Reject & Delete** removes the file.

Each of these is recorded in `log.md`.

## In git

A bundle is plain files, so a pull request is a review too. Commit the bundle before an
ingestion or a writing chat session, and the diff afterwards shows exactly what was added and
changed. To approve a concept by hand, set `status: stable` and add a `verified` line:

```yaml
status: stable
verified: { by: human:jane.doe, at: 2026-08-20T09:12:00Z }
```

`log.md` shows the order things happened in, which the diff alone doesn't.

## Flags

When the agent finds a concept that looks wrong or out of date, it can flag it for review.
A flag is an entry in `log.md` with the reason. It doesn't change the concept:

```markdown
- **Flag** — `systems/legacy-crm` flagged for review by agent:compendium-agent/0.1: it says the CRM was retired in 2024.
```

Search `log.md` for **Flag** to find them.

## Keeping it honest

- Changing a concept's body puts it back to `draft` and removes `verified`, so an edit always
  needs a fresh review.
- A concept from ingestion keeps a copy of its source in `references/`. Check the concept against
  it before you approve.
- Ingesting again never replaces a concept someone reviewed. The run lists it as kept; compare it
  with the new source and edit it by hand.
- Use `status: deprecated` for something that was true and isn't any more, so the history stays.
- `compendium list --status draft` shows what's waiting. See the [CLI reference](/compendium/reference/cli/#compendium-list).
