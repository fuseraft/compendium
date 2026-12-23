---
title: Web UI
description: Browse, ingest, chat with and review a bundle in the browser.
---

The Web UI is a server for working with bundles in the browser, one at a time. It also serves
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
| **Home** | The loaded bundle's concepts. Filter them by type, or search: results come best match first, each with the passage that matched (see [how search ranks](/compendium/guides/chat/#how-search-ranks)). Stale concepts are marked. Open one to read it: the concept page shows its trust tier, a warning once it's stale, the concepts that link to it, and its [comments](/compendium/guides/review/#comments-and-corrections). |
| **Chat** | Ask the agent about the bundle. Read-only. Each answer lists the concepts the agent read, with their trust. See [Chat](/compendium/guides/chat/). |
| **Ingest** | Upload files, ingest a local directory, or have the agent analyze a git repository. See [Ingestion](/compendium/guides/ingestion/#from-the-web-ui). |
| **Submissions** | Contributors submit text, files or a form, and follow what reviewers decided; reviewers decide on each item. See [Submissions](/compendium/guides/submissions/). |
| **Review** | Approve or delete drafts, and see the bundle's open comments, corrections and review requests. See [Review](/compendium/guides/review/). |
| **History** | With [history](/compendium/guides/review/#history) on, the bundle's recent changes and its deleted concepts. Each concept's page also has a **History** card to compare versions and restore one. |
| **New Bundle** | Create a bundle, like `compendium new`, and open it. Not shown when folder access is off. |
| **Load Bundle** | Switch to another of the server's bundles, or open one by path, or pick one from the `catalog` folders it finds. Called **Bundles** when folder access is off, and then lists only the server's bundles. |
| **Settings** | Configure the model provider. See [Configuration](/compendium/reference/configuration/). With sign-in on, only administrators see it, and the saved API key is never sent to the browser: leave the field blank to keep it. |
| **Audit Log** | With the audit log on, auditors read a day's entries. See [Sign-in and roles](/compendium/guides/sign-in/#the-audit-log). |

## Which bundles it serves

At startup the Web UI serves the bundles listed in `Compendium:Bundles`. Without that list it
serves the bundle at `Compendium:BundlePath`, if that directory exists.
`appsettings.json` sets it to `catalog/sample`, relative to the directory you start the server
in, which is the sample bundle in a source checkout. Point it at your own bundle with a
command-line option or an environment variable:

```bash
./Compendium.Web --urls http://localhost:5050 --Compendium:BundlePath /srv/catalogs/my-catalog
Compendium__BundlePath=/srv/catalogs/my-catalog ./Compendium.Web --urls http://localhost:5050
```

The bar at the top of every page names the bundle you're working in. **Load Bundle** switches to
another, and the choice is kept in a cookie for that browser. Home, Chat, Ingest and Review all
work on the bundle you picked, and a chat starts over when you switch. The REST API takes the
bundle as a parameter instead; see [REST API](/compendium/reference/api/#bundles).

### Several bundles

List each bundle with an `Id` (lowercase letters, digits and dashes), a `Path`, and optionally a
`Name` and a `Marking`. The marking is shown in a banner at the top of every page of that bundle,
for content such as CUI that must carry one:

```json
{
  "Compendium": {
    "AllowFolderAccess": false,
    "Bundles": [
      { "Id": "engineering", "Name": "Engineering", "Path": "/srv/catalogs/engineering" },
      { "Id": "hr-cui", "Name": "HR", "Path": "/srv/catalogs/hr", "Marking": "CUI" }
    ]
  }
}
```

Each bundle needs a folder of its own: the server won't start if one bundle's folder is inside
another's, or reaches it through a link, because the outer bundle would load and search the
inner one's files. Keep content that must stay apart in separate bundles.

### Folder access

`Compendium:AllowFolderAccess` (on by default) lets the UI open and create bundles by path, ingest a
directory, and analyze a repository on the server machine. Turn it off on a server other people
use: the UI then works only with the bundles in `Compendium:Bundles`, and shows no server paths.

To let other people in, turn on [sign-in](/compendium/guides/sign-in/): each person then sees only the
bundles their groups have a role in, and can only do what that role allows.
