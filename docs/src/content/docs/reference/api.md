---
title: REST API
description: Read, search and write concepts in the Web UI's bundles over JSON.
---

The [Web UI](/compendium/guides/web-ui/) serves a JSON API for its bundles, under `/api/bundles`
and `/api/concepts`. The examples assume it listens on `http://localhost:5050`.

:::caution
The API has no authentication: anyone who can reach it can change the bundle. See [Security](/compendium/security/).
:::

Concept ids contain slashes and go in the path as they are: `/api/concepts/systems/billing-service`.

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
  "links": [{ "id": "systems/inventory-service", "title": "Inventory Service" }]
}
```

## Search

```http
GET /api/concepts/search?q=reservation&type=Integration&tag=billing&limit=10
```

Finds concepts whose title, description or body contains `q`, regardless of case. `q` is required;
`limit` defaults to 10. Each result has a `snippet` with the match in `<mark>`:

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
      "snippet": "...notifies Inventory Service to release a <mark>reservation</mark> once payment settles."
    }
  ]
}
```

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

## Errors

Errors are JSON with an `error`, and sometimes the concept `id` or `details`:

```json
{ "error": "Concept not found", "id": "systems/nope" }
```

| Status | When |
|--------|------|
| `400` | A required field is missing, a value is invalid, no bundle is loaded, or the server has several bundles and the call didn't name one. |
| `404` | The concept or the bundle doesn't exist, or you can't use that bundle. |
| `409` | Creating a concept whose id is taken. |

Every write is attributed to `process:compendium-api/0.1` and recorded in `log.md`.
