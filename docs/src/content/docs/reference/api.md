---
title: REST API
description: Read, search and write concepts in the Web UI's bundles over JSON.
---

The [Web UI](/compendium/guides/web-ui/) serves a JSON API for its bundles, under `/api/bundles`
and `/api/concepts`. The examples assume it listens on `http://localhost:5050`.

:::caution
Without [sign-in](/compendium/guides/sign-in/), anyone who can reach the API can change every bundle. See [Security](/compendium/security/).
:::

Concept ids contain slashes and go in the path as they are: `/api/concepts/systems/billing-service`.

With sign-in on, the API takes the signed-in browser session, answers `401` without one, and applies the
caller's [role](/compendium/guides/sign-in/#roles) in the bundle: reading needs Reader, writing needs
Contributor. A new concept always starts as a draft; another reviewer approves it. Writes are attributed to
`human:<user name>`.

## Bundles

```http
GET /api/bundles
```

Lists the bundles you can use, with the `id` to pass to the other calls:

```json
[
  { "id": "engineering", "name": "Engineering", "marking": null, "conceptCount": 412 },
  { "id": "hr-cui", "name": "HR", "marking": "CUI", "conceptCount": 87 }
]
```

Every `/api/concepts` call takes a `bundle` parameter, for example
`GET /api/concepts?bundle=hr-cui&type=System`. You can leave it out when the server has only one
bundle. A bundle you can't use gets the same `404` as one that doesn't exist.

## List concepts

```http
GET /api/concepts?type=System&status=stable&tag=finance&limit=100&offset=0
```

Every parameter is optional. `type`, `status` and `tag` match regardless of case. `limit` defaults
to 100. Results are ordered by id.

```json
[
  {
    "id": "systems/billing-service",
    "type": "System",
    "title": "Billing Service",
    "description": "Owns invoicing and payment collection for all customer orders.",
    "status": "stable",
    "tags": ["billing", "finance"],
    "generated": { "by": "human:compendium-team", "at": "2026-08-16T00:00:00Z" }
  }
]
```

## Get a concept

```http
GET /api/concepts/systems/billing-service
```

Returns the summary fields plus the full `frontmatter`, the markdown `body`, its `sources`, and the
concepts it `links` to:

```json
{
  "id": "systems/billing-service",
  "type": "System",
  "title": "Billing Service",
  "description": "Owns invoicing and payment collection for all customer orders.",
  "status": "stable",
  "tags": ["billing", "finance"],
  "frontmatter": { "type": "System", "title": "Billing Service", "status": "stable", "...": "..." },
  "body": "# Overview\n\nThe Billing Service issues invoices...",
  "sources": [],
  "links": [{ "id": "systems/inventory-service", "title": "Inventory Service" }],
  "linkedFrom": [{ "id": "processes/order-fulfillment", "title": "Order Fulfillment" }],
  "trust": "unverified",
  "staleAfter": null,
  "stale": false
}
```

`linkedFrom` lists the concepts that link to this one. `trust` is OKF's trust tier from
`verified`: `unverified`, `machine-confirmed` or `human-reviewed`. `stale` is true once
`staleAfter` (the concept's `stale_after`) has passed. These four fields were added in v0.3.0.

## Search

```http
GET /api/concepts/search?q=reservation&type=Integration&tag=billing&limit=10
```

Finds concepts by the words in `q`, best match first: words in the title count most, then tags,
id and description, then the body, and trust moves results up or down (see
[how search ranks](/compendium/guides/chat/#how-search-ranks)). `q` is required; `limit` defaults
to 10, at most 100. Each result has a `snippet`, the passage that matched as HTML: the concept's
text is encoded and matched words are in `<mark>`.

```json
{
  "query": "reservation",
  "count": 1,
  "results": [
    {
      "id": "integrations/billing-to-inventory",
      "type": "Integration",
      "title": "Billing to Inventory: reservation release",
      "description": "Billing Service notifies Inventory Service to release a reservation once payment settles.",
      "snippet": "When the Billing Service confirms payment, it publishes an event that releases the stock <mark>reservation</mark>…",
      "status": "stable",
      "trust": "unverified",
      "stale": false,
      "score": 9.2,
      "matched": ["reservation"]
    }
  ]
}
```

Before v0.3.0, results were every concept containing `q` as one string, in id order, and the
snippet wasn't encoded. `status`, `trust`, `stale`, `score` and `matched` were added in v0.3.0.

## Create a concept

```http
POST /api/concepts
Content-Type: application/json

{
  "type": "System",
  "title": "Notification Service",
  "description": "Sends order emails.",
  "body": "# Overview\n\nSends order emails.",
  "tags": ["email"],
  "status": "draft"
}
```

`type`, `title` and `body` are required. Without a `description`, one is made from the body.
`status` defaults to `draft`; creating a concept as `stable` also marks it `verified` by
`process:compendium-api/0.1`. The id comes from the type and title, and an existing id is a
`409`.

```json
{ "id": "systems/notification-service", "message": "Concept created successfully" }
```

## Replace a body

```http
PUT /api/concepts/systems/notification-service/body
Content-Type: application/json

{ "body": "# Overview\n\nSends order and shipping emails." }
```

The concept goes back to `draft` and loses `verified`.

## Add a link

```http
POST /api/concepts/systems/notification-service/links
Content-Type: application/json

{ "toId": "systems/billing-service", "linkText": "Billing", "section": "Integrations" }
```

Adds `[Billing](…)` under the `# Integrations` heading, creating the heading if needed. It
changes the body, so the concept goes back to `draft`.

## Flag for review

```http
POST /api/concepts/systems/notification-service/flag
Content-Type: application/json

{ "reason": "Owner unknown" }
```

Records the flag in `log.md` and leaves the concept unchanged.

## History

Added in v0.3.0, for a bundle with [history](/compendium/guides/review/#history) on. Without it,
these calls answer `409` with the reason.

```http
GET /api/history
```

The bundle's recent changes, newest first (`limit`, default 50, at most 500), and the concepts
deleted from it:

```json
{
  "changes": [
    {
      "version": "3f9c2e1d…",
      "author": "human:jdoe@agency.gov",
      "at": "2026-12-23T10:04:00+00:00",
      "action": "approve",
      "summary": "Approve systems/billing-service"
    }
  ],
  "deleted": [
    { "id": "systems/legacy-crm", "deletedBy": "human:ann@agency.gov", "deletedAt": "…", "lastVersion": "8a1b…^" }
  ]
}
```

`action` is `create`, `update`, `link`, `flag`, `approve`, `deprecate`, `draft`, `delete`,
`restore`, `ingest`, or `commit` for a commit made outside Compendium. A flag has its reason in
`detail`.

```http
GET /api/history/systems/billing-service
```

The concept's changes, in the same form.

```http
GET /api/history/systems/billing-service?version=3f9c2e1d
```

The concept as it was in that version: its `text`, the lines that version changed (`changes`), and
how the concept differs now (`comparedWithNow`). Each line has a `kind` (`context`, `added`,
`removed` or `hunk`) and its `text`. A version is a commit id, with `^` for the one before it.

```http
POST /api/history/systems/billing-service
Content-Type: application/json

{ "version": "3f9c2e1d" }
```

Restores the concept to that version as a new `draft`. Needs the Contributor role. To bring back a
deleted concept, use its `lastVersion`.

## Comments

Added in v0.3.0. Comments, suggested corrections and review requests never change a concept by
themselves. See [Comments and corrections](/compendium/guides/review/#comments-and-corrections).

```http
GET /api/comments
GET /api/comments/systems/billing-service
```

The bundle's open threads, or all of a concept's threads, oldest first:

```json
[
  {
    "id": "c-4be1a07c93d2",
    "concept": "systems/billing-service",
    "kind": "correction",
    "state": "open",
    "by": "human:rita@agency.gov",
    "at": "2026-12-23T09:30:00+00:00",
    "text": "Card payments too.",
    "quote": "collects payment via the payment processor",
    "suggestion": "collects card and bank payments via the payment processor",
    "replies": []
  }
]
```

`kind` is `comment`, `correction` or `review-request`; `state` is `open`, `resolved`, `accepted` or
`declined`.

```http
POST /api/comments/systems/billing-service
Content-Type: application/json

{ "kind": "correction", "text": "Card payments too.", "quote": "…", "suggestion": "…" }
```

Starts a thread and answers `201` with it. Anyone who can read the bundle may. A comment needs
`text`; a correction needs `quote` and `suggestion`; `quote` is optional otherwise.

```http
POST /api/comments/systems/billing-service?thread=c-4be1a07c93d2
Content-Type: application/json

{ "action": "accept" }
```

Acts on a thread. `reply` (with `text`) is open to anyone who can read the bundle. `close` (with an
optional `text`) is for the comment's author or a contributor, and declines a correction. `accept`
needs the Contributor role and applies a correction, which puts the concept back to `draft`; it
answers `400` when the passage isn't in the concept exactly once.

## Submissions

Added in v0.3.0. See [Submissions](/compendium/guides/submissions/). These need the Contributor role.
A contributor sees only their own submissions, and someone else's answers `404`.

```http
GET /api/submissions
GET /api/submissions/s-4be1a07c93d2
```

Submissions, newest first, or one:

```json
{
  "id": "s-4be1a07c93d2",
  "title": "Notes from the ops review",
  "by": "human:sam@agency.gov",
  "at": "2026-12-23T09:30:00+00:00",
  "state": "open",
  "items": [
    { "id": "i1", "title": "Payroll", "content": "Payroll runs on the 25th.",
      "decision": { "outcome": "new-concept", "by": "human:rae@agency.gov", "at": "…", "concept": "notes/payroll-run" } },
    { "id": "i2", "title": "Gossip", "content": "Billing might move." }
  ],
  "messages": []
}
```

`state` is `open` (something waits for a reviewer), `changes-requested`, `closed` or `withdrawn`.
An item without a `decision` is waiting.

```http
POST /api/submissions
Content-Type: application/json

{ "title": "Notes from the ops review", "note": "…", "items": [ { "title": "Payroll", "content": "…" } ] }
```

Or with a form: `{ "form": "incident", "fields": { "summary": "Disk full", "severity": "high" } }`.
Answers `201` with the submission.

```http
POST /api/submissions/s-4be1a07c93d2
Content-Type: application/json

{ "action": "decide", "item": "i1", "outcome": "new-concept", "type": "Note", "title": "Payroll run", "description": "When pay goes out." }
```

| `action` | Who | Fields |
|----------|-----|--------|
| `decide` | A reviewer, never on their own submission with sign-in on | `item`, `outcome` and what it needs: `new-concept` (`type`, `title`, optional `description` and `body`), `update-concept` (`concept`, `body`), `link` (`concept`, `linkTo`, optional `linkText` and `section`), `record`, `rejected` or `changes-requested` (`reason`, required for these two). |
| `revise` | The submitter, for an item with changes requested | `item`, `title`, `text` |
| `withdraw` | The submitter | |
| `message` | The submitter or a reviewer | `text` |

## Integration map

Added in v0.3.0. The bundle's systems and how data moves between them; see
[Integrations](/compendium/guides/web-ui/#integrations). Needs the Reader role.

```http
GET /api/map?bundle=engineering&filter=billing
```

```json
{
  "nodes": [ { "key": "systems/billing-service", "label": "Billing Service", "concept": "systems/billing-service" },
             { "key": "name:financedw", "label": "FinanceDW", "concept": null } ],
  "edges": [ { "from": "systems/billing-service", "to": "systems/inventory-service", "via": "integrations/billing-to-inventory",
               "title": "Billing to Inventory: reservation release", "purpose": "…", "evidence": [ "ADR-014 Billing/Inventory decoupling" ],
               "trust": "stable, unverified" } ]
}
```

`filter` keeps the systems whose name or id contains it, with their neighbours.

```http
GET /api/map/path?from=systems/orders&to=name:financedw
```

Answers `{ "from", "to", "paths" }`, each path a list of edges, shortest first; `404` if either key isn't
on the map.

## Bookmarks

Added in v0.3.0. Your bookmark folders in a bundle, and the ones colleagues share with you there.
Needs the Reader role.

```http
GET /api/bookmarks?bundle=hr
```

```json
{
  "folders": [
    { "id": "saved", "name": "Saved", "owner": "human:ann@agency.gov", "sharedWith": [],
      "items": [ { "concept": "systems/billing-service", "title": "Billing Service", "at": "…" } ] }
  ],
  "shared": []
}
```

An item whose concept no longer exists has a `null` title.

```http
POST /api/bookmarks?bundle=hr
Content-Type: application/json

{ "action": "toggle", "folder": "saved", "concept": "systems/billing-service" }
```

| `action` | Fields |
|----------|--------|
| `toggle` | `concept`, and `folder` (default `saved`): saves it, or removes it if it's there. |
| `create` | `name` |
| `rename`, `delete` | `folder`, and `name` to rename. `saved` can't be renamed or deleted. |
| `share` | `folder`, `people` (user names; an empty list stops sharing). Needs sign-in on. |

Each answers with the same body as `GET`.

## Reports

Added in v0.3.0. A bundle's usage and content health; needs the Curator role. `months` is 1 to 12,
counted back from the start of this month.

```http
GET /api/reports?bundle=hr&months=3
```

```json
{
  "from": "2026-10-01T00:00:00Z", "to": "2026-12-23T09:30:00Z",
  "searches": 412, "searchesWithoutResults": 37,
  "unanswered": [ { "query": "payroll dates", "count": 9 } ],
  "concepts": [
    { "id": "systems/billing-service", "title": "Billing Service", "status": "stable",
      "views": 51, "apiReads": 4, "assistantReads": 18, "assistantCited": 11, "savedBy": 3,
      "attention": [ "Past its review date (2026-06-01)" ] }
  ]
}
```

`unanswered` is empty unless the server keeps search text. Concepts that may need attention come first.

## Releases

Added in v0.3.0. Sanitized copies of a bundle's concepts for a bundle with a lower level; see
[Releasing to a lower level](/compendium/guides/web-ui/#releasing-to-a-lower-level). The bundle in the
query is always the one the content comes from. The drafter sees their own releases, and a release
authority for the bundle sees all of them; anyone else gets `404`.

```http
GET /api/releases?bundle=program-x
GET /api/releases/r-9c01d2e4f5a6?bundle=program-x
```

```json
{
  "id": "r-9c01d2e4f5a6", "source": "systems/tracker", "target": "engineering",
  "type": "System", "title": "Tracking service", "description": "", "body": "A service tracks objects.",
  "by": "human:dee@agency.gov", "at": "…", "note": "Grid and sensor removed.",
  "state": "approved", "decidedBy": "human:ray@agency.gov", "decidedAt": "…", "released": "system/tracking-service"
}
```

`state` is `pending`, `approved` or `rejected`.

```http
POST /api/releases?bundle=program-x
Content-Type: application/json

{ "concept": "systems/tracker", "target": "engineering", "type": "System", "title": "Tracking service",
  "description": "", "body": "A service tracks objects.", "note": "Grid and sensor removed." }
```

Needs the Contributor role. `target` must be a bundle with a lower level that the caller can read;
otherwise the answer is `400`. Answers `201` with the release.

```http
POST /api/releases/r-9c01d2e4f5a6?bundle=program-x
Content-Type: application/json

{ "action": "approve" }
```

`action` is `approve`, or `reject` with a `reason`. Only a release authority for the bundle decides,
and with sign-in on, never on a release they drafted (`403`).

## Errors

Errors are JSON with an `error`, and sometimes the concept `id` or `details`:

```json
{ "error": "Concept not found", "id": "systems/nope" }
```

| Status | When |
|--------|------|
| `400` | A required field is missing, a value is invalid, no bundle is loaded, or the server has several bundles and the call didn't name one. |
| `401` | Sign-in is on and the call has no session. |
| `403` | Your role in the bundle doesn't allow it, or a new concept wasn't a draft while sign-in is on. |
| `404` | The concept, the bundle or the version doesn't exist, or you can't use that bundle. |
| `409` | Creating a concept whose id is taken, or asking for history in a bundle without it. |

Every write is attributed to `process:compendium-api/0.1`, or to the signed-in user, and recorded in `log.md`.
