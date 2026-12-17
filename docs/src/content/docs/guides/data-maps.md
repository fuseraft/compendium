---
title: Data maps
description: Ingest field-level data-lineage spreadsheets as one concept per integration, with its source and destination systems.
---

A **data map** is a spreadsheet that documents how an integration or batch job moves data: which
source columns feed which destination columns, and what happens on the way. Compendium recognizes
one and writes one concept per integration, with every field mapping in a table, rather than one
concept per row.

## The columns

| Column | What it holds |
|--------|---------------|
| `Int Name` | The integration or batch job. Rows with the same name become one concept. |
| `Record Type` | `1-High-Level Overview` for the row describing the integration, `2-Field Mapping` for each mapped field. |
| `SRC DB`, `SRC Schema`, `SRC Table`, `SRC Column` | Where the field comes from. |
| `DST DB`, `DST Schema`, `DST Table`, `DST Column` | Where it goes. |
| `Details` | The overview text, or the field's transformation and business rules. |

Leave a cell empty or write `N/A` when it doesn't apply, such as a schema for a file destination.

A `.csv` or `.xlsx` file is treated as a data map when its header row has `Int Name`,
`Record Type`, `SRC Column` and `DST Column`, in any letter case. The other columns are optional:
a missing one reads as `N/A`. Anything else is ingested a row at a time as usual.
In an Excel workbook, only the first worksheet is read as a data map.

## Ingesting

```bash
compendium ingest --source datamaps/ --bundle my-catalog --type "Data Map"
```

That puts the concepts in `data-maps/`. On the Web UI's **Ingest** page, add the type
`Data Map` and upload the files.

## What a concept looks like

```markdown
---
type: Data Map
title: "Nightly Sales Export"
description: "Exports the day's settled orders to the finance data warehouse."
tags: [imported, csv]
status: draft
generated: { by: process:compendium-ingest/0.1, at: 2026-08-20T09:00:00Z }
sources:
  - id: ingest
    resource: /references/sales-datamap.csv
    title: "sales-datamap.csv"
source_systems: "OrdersDB"
destination_systems: "FinanceDW"
destination_types: "Database"
field_count: "2"
---

# Overview

Exports the day's settled orders to the finance data warehouse.

**Field Mappings:**

| Source | Destination | Details |
|--------|-------------|---------|
| OrdersDB.dbo.Orders.OrderId | FinanceDW.sales.Fact_Sales.OrderKey | Direct copy |
| OrdersDB.dbo.Orders.Total | FinanceDW.sales.Fact_Sales.Amount | Converted to USD |

**Source Systems:**

- OrdersDB

**Destination Systems:**

- FinanceDW

# Details

- **source_systems:** OrdersDB
- **destination_systems:** FinanceDW
- **destination_types:** Database
- **field_count:** 2
```

The frontmatter fields let the agent answer lineage questions without reading every table:

| Field | What it lists |
|-------|---------------|
| `source_systems` | The distinct `SRC DB` values. |
| `destination_systems` | The distinct `DST DB` values. A mapping with no `DST DB` is named from its `Details` and `DST Column`: `File (CSV)`, `Email`, `File (SFTP)`, `API`, `Report`, `SharePoint`, or `File/External`. |
| `destination_types` | The kinds of destination: `Database`, `File`, `Email`, `API`, `Report` and so on. |
| `field_count` | How many field mappings the integration has. |

## Asking about lineage

With data maps in the bundle, the agent can answer questions like:

- "Which integrations read from OrdersDB?"
- "What feeds FinanceDW.sales.Fact_Sales?"
- "Which jobs send files over SFTP?"

It finds them by searching concept text, so the answers are as complete as the spreadsheets.
