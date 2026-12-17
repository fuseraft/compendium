---
title: Web UI
description: Browse, ingest, chat with and review a bundle in the browser.
---

The Web UI is a local server for working with one bundle at a time in the browser. It also serves
the [REST API](/compendium/reference/api/).

## Running it

From a release archive (see [Install](/compendium/start/install/#the-web-ui)):

```bash
./Compendium.Web --urls http://localhost:5050
```

From a source checkout:

```bash
dotnet run --project src/Compendium.Web
```

Then open <http://localhost:5050>. It's meant for the person running it. Read
[Security](/compendium/security/) before you let anyone else reach it.

## Pages

| Page | What it's for |
|------|---------------|
| **Home** | The loaded bundle's concepts. Filter them by type, or search titles and descriptions. Open one to read it. |
| **Chat** | Ask the agent about the bundle. Read-only. See [Chat](/compendium/guides/chat/). |
| **Ingest** | Upload files, ingest a local directory, or have the agent analyze a git repository. See [Ingestion](/compendium/guides/ingestion/#from-the-web-ui). |
| **Review** | Approve or delete drafts. See [Review](/compendium/guides/review/). |
| **New Bundle** | Create a bundle, like `compendium new`, and load it. |
| **Load Bundle** | Open a bundle by path, or pick one from the `catalog` folders it finds. |
| **Settings** | Configure the model provider. See [Configuration](/compendium/reference/configuration/). |

## Which bundle it opens

At startup the Web UI loads the bundle at `Compendium:BundlePath`, if that directory exists.
`appsettings.json` sets it to `catalog/sample`, relative to the directory you start the server
in, which is the sample bundle in a source checkout. Point it at your own bundle with a
command-line option or an environment variable:

```bash
./Compendium.Web --urls http://localhost:5050 --Compendium:BundlePath /srv/catalogs/my-catalog
Compendium__BundlePath=/srv/catalogs/my-catalog ./Compendium.Web --urls http://localhost:5050
```

**Load Bundle** switches to another one while it runs. The bundle you load is the one the Chat,
Ingest and Review pages and the REST API work on, for every browser tab.
