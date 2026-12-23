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

## History

Added in v0.3.0. Make the bundle a git repository and turn history on in its
[spec](/compendium/guides/bundles/#the-bundle-spec):

```bash
cd my-catalog
git init && git add -A && git commit -m "Start"
```

```json
{ "history": "git" }
```

From then on, every change Compendium makes is one commit: an edit, a link, a flag, an approval, a
deletion, a restore, or an ingestion run. The Web UI, the API, the agent and the CLI all record
their changes this way.

- **Who:** the commit's author is whoever made the change (`human:jdoe@agency.gov` with sign-in
  on, or the agent or process). The committer is `Compendium`.
- **What:** each commit holds only the files the change touched, the concept and `log.md`. Other
  files in the repository, staged or not, are left as they are, so you can still edit and commit
  by hand next to it.
- **Why:** the commit message says what happened (`Approve systems/billing-service`) and carries a
  flag's reason. The `Compendium-Actor`, `Compendium-Action` and `Compendium-Concept` trailers let
  other tools read it.

Compendium commits without running the repository's hooks and without signing. If a change can't
be committed (git isn't installed, or the folder isn't a repository), the change is still made,
and the message says it wasn't added to the history.

### Comparing and restoring

A concept's page has a **History** card listing its changes, flags included, newest first. **What
changed** shows the lines a change added and removed; **Compare with now** shows how the concept
differs today. The **History** page lists the bundle's recent changes and the concepts that were
deleted; a deleted concept's page shows its history too.

A contributor can **restore** an earlier version. Restoring is a new change, so nothing in between
is lost. The restored concept is a `draft` without `verified`, like any edit, and a reviewer
approves it again.

The API has the same: see [History](/compendium/reference/api/#history).

:::caution
A deleted concept stays in git history, and anyone who can read the bundle can read it there. If
content was put in the wrong bundle, deleting it isn't enough: remove it from the repository's
history too, with a tool such as `git filter-repo`, and from every clone.
:::

## Flags

When the agent finds a concept that looks wrong or out of date, it can flag it for review.
A flag is an entry in `log.md` with the reason. It doesn't change the concept:

```markdown
- **Flag** — `systems/legacy-crm` flagged for review by agent:compendium-agent/0.1: it says the CRM was retired in 2024.
```

Search `log.md` for **Flag** to find them.

## Comments and corrections

Added in v0.3.0. Anyone who can read a concept can leave one of three things on its page, under
**Comments**:

- a **comment**, on the whole concept or on a passage of it;
- a **suggested correction**: the passage to replace and the text to put in its place;
- a **review request**, which is also recorded as a [flag](#flags).

To quote a passage, select it in the concept and click **Quote the text I selected**.

Comments never change the concept. Anyone can reply. The person who wrote a comment, or a
contributor, can resolve it. A contributor can **accept** a correction: Compendium replaces the
passage in the concept's markdown, and the concept goes back to `draft` without `verified`, like any
other edit, so a reviewer approves it again. If the passage has changed since, or isn't written
exactly that way in the markdown (a link or emphasis in the middle of it, say), Compendium won't
guess: edit the concept by hand and resolve the comment. **Decline** closes a correction without
changing anything.

The **Review** page lists every open comment, correction and review request in the bundle.

Comments are kept beside the concepts in `.compendium/comments/`, one JSON file per concept, so the
bundle stays plain OKF for every other tool. With [history](#history) on, each comment, reply and
decision is a commit too.

## Keeping it honest

- Changing a concept's body puts it back to `draft` and removes `verified`, so an edit always
  needs a fresh review.
- A concept from ingestion keeps a copy of its source in `references/`. Check the concept against
  it before you approve.
- Ingesting again never replaces a concept someone reviewed. The run lists it as kept; compare it
  with the new source and edit it by hand.
- Use `status: deprecated` for something that was true and isn't any more, so the history stays.
- `compendium list --status draft` shows what's waiting. See the [CLI reference](/compendium/reference/cli/#compendium-list).
