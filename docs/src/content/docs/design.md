---
title: How Compendium works
description: The projects, how data flows through them, and the decisions behind the design.
---

Compendium is a .NET 10 solution of five projects. Everything it knows is in the bundle's
files, and it has no database or service of its own.

```mermaid
graph TD
    U["compendium CLI<br/>Web UI · REST API"]
    F[Files and exports] -->|ingest| I[Compendium.Ingest]
    I -->|draft concepts| B[(OKF bundle<br/>in git)]
    B -->|read| A[Compendium.Agent]
    A -->|draft writes| O[Compendium.Okf]
    O --> B
    R[Git repository] -.->|repository analysis| A
    U --> I
    U --> A
```

| Project | What it does |
|---------|--------------|
| `Compendium.Okf` | Reads a bundle (`BundleLoader`, `OkfParser`, `Links`), writes concepts and `log.md` (`ConceptWriter`, `ConceptLog`), and creates new bundles (`BundleScaffold`). Everything else writes concepts through it, except ingestion. |
| `Compendium.Ingest` | One `IDocumentExtractor` per file format, the `IngestionPipeline` that dispatches to them and copies sources into `references/`, and `ConceptBuilder`, which renders a record as a concept. |
| `Compendium.Agent` | The system agent (`CompendiumAgentFactory`) on the Microsoft Agent Framework with an OpenAI-compatible client, its tools (`CompendiumTools`), where the file tools may read (`ReadRoots`), and the model settings and OS key stores. |
| `Compendium.Cli` | The `compendium` commands. |
| `Compendium.Web` | The Blazor Server UI and the REST API (`ConceptsController`, `BundlesController`), over the bundles in `BundleCatalog`. `BundleAccess` decides who may use each one, and every page and API call works in one bundle at a time. |

## Decisions

**The files are the catalog.** A concept is a markdown file anyone can read, diff and review.
Compendium keeps no index or cache beyond what it loads into memory, so a bundle edited by hand,
by git, or by another tool is picked up the next time it's loaded.

**OKF, plus a small extension.** Concepts follow the
[Open Knowledge Format](https://github.com/GoogleCloudPlatform/knowledge-catalog/blob/main/okf/SPEC.md):
provenance in `sources`, trust in `generated` and `verified`, lifecycle in `status`, and a
`log.md` of changes. The only Compendium-specific file is the optional bundle spec in
`.compendium/config.json`, and a bundle without one is plain OKF.

**Draft by default.** Most of a catalog built this way is written by programs and agents. So
nothing they write counts until a person reviews it: every write is a `draft`, `generated` says
who wrote it, and only a person sets `stable` and `verified`. The agent is told the difference
and passes it on in its answers.

**Ingestion is deterministic.** Extractors turn files into concepts without a model, so a run is
repeatable, cheap and offline. The agent is for reasoning over the result, and for the one job
an extractor can't do, which is reading a code repository.

**One agent, scoped tools.** The agent gets read tools always and write tools only when you ask.
Its file tools are confined to the bundle (and a repository you hand it), because the documents
it reads may try to steer it. See [Security](/compendium/security/).

**Retrieval reads the bundle the way OKF intends, with no vectors.** The agent finds content
with ranked keyword search over the fields OKF defines, the folders' `index.md` files (OKF's
progressive disclosure), and the links between concepts in both directions, and it weighs OKF's
trust signals: `status`, the trust tier from `verified`, and `stale_after`. There are no
embeddings and no vector store. An embedding is a second copy of the content, in a form nobody
can read or review, that has to be protected like the original, kept in step with every edit and
deleted with it. Keyword search is explainable (every result says which words matched), works
offline, and can't leak one bundle's content into another's results.

**Any OpenAI-compatible model.** Compendium talks the OpenAI chat API to whatever base URL you
give it, so a LiteLLM proxy in front of your organization's models, OpenAI, or a local Ollama
all work.

## What's not built yet

The aim is to connect to where an organization's documents already live. Today Compendium reads
files, so knowledge in SharePoint, Confluence or a wiki gets in through an export or a synced
folder. There are no connectors that read those systems directly, and no incremental sync.
