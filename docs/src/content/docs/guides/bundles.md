---
title: Bundles and concepts
description: What's in an OKF bundle, what a concept file looks like, how concepts link, and how status and provenance work.
---

A **bundle** is a directory. Each **concept** in it is a markdown file with YAML frontmatter,
following the [Open Knowledge Format](https://github.com/GoogleCloudPlatform/knowledge-catalog/blob/main/okf/SPEC.md)
(OKF). Compendium has no database: the files are the catalog, so you can read a bundle without
Compendium, keep it in git, and review changes as diffs.

## Layout

`compendium new my-catalog` creates:

```text
my-catalog/
├── index.md                  what this bundle holds (see Indexes)
├── log.md                    every change, newest first
├── .compendium/config.json   the bundle spec (optional)
├── .compendium/comments/     comments on concepts (see Review)
├── .compendium/submissions/  submissions waiting for review, and decided ones
├── .compendium/forms/        forms for submitting (optional)
├── .compendium/releases/     sanitized copies drafted for a lower-level bundle
├── references/               copies of ingested source files
└── systems/
    └── example-system.md     a concept
```

Concepts are in a folder per type: `systems/`, `processes/`, `integrations/`, `documents/`, and so
on. Compendium names the folder after the type, lowercased and pluralized (`Data Map` becomes
`data-maps/`). Every `.md` file under the bundle except `index.md` and `log.md` is loaded as a
concept.

A concept's **id** is its path from the bundle root without `.md`: `systems/billing-service`. The
CLI, the agent, the API and the Web UI all use that id.

## A concept

```markdown
---
type: System
title: Billing Service
description: Owns invoicing and payment collection for all customer orders.
tags: [billing, finance]
status: stable
generated: { by: human:compendium-team, at: 2026-08-16T00:00:00Z }
verified: { by: user:web-ui, at: 2026-08-20T09:12:00Z }
sources:
  - id: ingest
    resource: /references/billing-runbook.pdf
    title: "billing-runbook.pdf"
---

# Overview

The Billing Service issues invoices and collects payment.

# Integrations

Once payment settles, Billing publishes an event consumed by
[Inventory](inventory-service.md).
```

| Field | What it means |
|-------|---------------|
| `type` | The kind of thing: `System`, `Process`, `Integration`, `Document`, or any type your bundle uses. |
| `title` | The display name. Defaults to the id. |
| `description` | One sentence. Search and listings show it. |
| `tags` | Free-form labels. Ingested concepts get `imported` and the source format, such as `pdf`; agent-written ones get `agent-authored`. |
| `status` | `draft`, `stable` or `deprecated`. A concept without one is `stable`, as OKF says. See [Status](#status). |
| `generated` | Who last wrote the content, and when. |
| `verified` | Who confirmed it, and when: one `{ by, at }` or a list of them. Approving adds an entry. |
| `stale_after` | Optional. The date the content should be checked again; from then on it's shown as stale. |
| `sources` | Where the content came from. Ingestion points `resource` at the copy in `references/`. |

Ingestion can add more fields from the source, such as an email's `from` or a data map's
`source_systems`. A source field can't overwrite the fields above: one named `status` is written
as `source_status`.

### Who wrote it

`generated.by` and `verified.by` name an actor:

| Actor | Written when |
|-------|--------------|
| `process:compendium-ingest/0.1` | `compendium ingest` or the Web UI's Ingest page imports a file |
| `agent:compendium-agent/0.1` | The agent creates or edits a concept |
| `process:compendium-api/0.1` | A program writes through the [REST API](/compendium/reference/api/) |
| `user:web-ui` | Someone approves or deletes a concept in the Web UI |

## Status

- **`draft`**: not reviewed yet. Everything ingestion and the agent write starts here.
- **`stable`**: a person reviewed it. Approving a concept sets `status: stable` and adds `verified`.
- **`deprecated`**: kept for history, no longer current.

Changing a concept's body, by any route, puts it back to `draft` and removes `verified`, since
nobody has reviewed the new text. The agent can't set `stable` or `verified`. See [Review](/compendium/guides/review/).

### Trust

Compendium reads OKF's trust tiers from `verified`:

- **unverified**: no `verified`.
- **machine-confirmed**: verified only by processes or agents.
- **human-reviewed**: verified by at least one `human:` actor, such as a person signed in to the
  Web UI (see [Sign-in](/compendium/guides/sign-in/)).

A concept is **stale** once its `stale_after` date has passed. Search, the agent, the concept page
and the API show status, trust tier and staleness together, such as `stable, human-reviewed` or
`draft, unverified, stale since 2026-09-01`. They are signals, not access control: a stale or
deprecated concept still shows up, just lower in search results.

## Links

Concepts link with ordinary relative markdown links to each other's files:
`[Inventory](inventory-service.md)` or `[the integration](../integrations/billing-to-inventory.md)`.
A link to a concept that doesn't exist, or to a web page, is allowed.

The agent and the API add links under a named section heading, creating the heading if the
concept doesn't have it yet.

## The log

`log.md` records each change in a date heading, newest first:

```markdown
# Log

## 2026-08-20

- **Status Update** — `systems/billing-service` status changed to stable by user:web-ui.
- **Creation** — created `systems/notification-service` (by agent:compendium-agent/0.1).
```

Creations, body updates (adding a link is one), flags for review, status changes, deletions and
proposed new types are all logged. An ingestion run adds one entry saying what it created,
refreshed and kept.

## The bundle spec

`.compendium/config.json` is optional. It declares the concept types the bundle expects, so the
agent grows the catalog within them. It's a Compendium extension, not part of OKF.

```json
{
  "name": "my-catalog",
  "description": "Systems and integrations behind order fulfillment.",
  "types": {
    "System": {
      "directory": "systems",
      "description": "An application, service, or database.",
      "recommended_fields": ["owner", "runbook"]
    },
    "Integration": {
      "directory": "integrations",
      "description": "A data flow between two systems."
    }
  },
  "allow_new_types": "propose"
}
```

| Field | What it does |
|-------|--------------|
| `types` | The declared types. The agent reads them, with their descriptions, before it creates a concept. Keep `directory` set to the lowercased plural of the type name, since that's where Compendium writes concepts of the type. |
| `allow_new_types` | `closed` refuses agent-created concepts of an undeclared type. Any other value (`open` or `propose`, the default) lets the agent create one, and logs a **New type proposed** entry so you can add the type to the spec or re-type the concept. |
| `history` | `git` makes every change Compendium writes to the bundle a git commit, so you can see who changed what and restore an earlier version. See [History](/compendium/guides/review/#history). Added in v0.3.0. |

A bundle without a spec, or whose spec declares no types, accepts any type.

## Indexes

OKF's `index.md` lets a person or an agent see what a folder holds before opening anything. Any
folder can have one:

```markdown
# Core systems

* [Billing Service](systems/billing-service.md) - Owns invoicing and payment collection.
* [Legacy](systems/legacy/) - Systems being retired.
```

Compendium reads an `index.md` you write, and lists anything it leaves out under "Not listed in
index.md", so an out-of-date index never hides a concept. A folder without one gets an index built
from its concepts' titles and descriptions, grouped by type.

`compendium index --bundle my-catalog --write` writes an `index.md` into every folder that has
none, for other OKF tools to read. It marks those files as generated and rewrites them when the
concepts change; an `index.md` you wrote is never touched. Delete the marker line to take one over.
