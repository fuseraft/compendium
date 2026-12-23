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
| **Reports** | For a bundle's curators: how its concepts are used, and which may need attention. See [Usage and content health](#usage-and-content-health). |
| **Integrations** | The bundle's systems and how data moves between them: trace a path, filter, and ask about it. See [Integrations](#integrations). |
| **Your contributions** | What you've written, reviewed, commented and submitted in the bundle. See [Profiles](#profiles). |
| **Saved** | Your bookmarks in the bundle, in folders. Save a concept from its page; with sign-in on, share a folder with colleagues. See [Bookmarks](#bookmarks). |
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

A chat transcript saved from a bundle with a marking carries it on its first and last lines.

### Bookmarks

Added in v0.3.0. Every concept page has **Save to**: one button per folder of yours, starting with
**Saved**. **Saved** in the menu lists your folders, where you add, rename and delete them.

Bookmarks are personal, so the server keeps them under `Compendium:DataPath`, not in the bundle. Each
bundle has its own: a folder holds concepts from one bundle, and you see a bundle's bookmarks when you
work in it.

With sign-in on, you can share a folder: list the user names it's for. Each of them sees it under
**Shared with you**, read-only, but only in that bundle, so only if they can read it; anyone else
named sees nothing. Sharing is in the [audit log](/compendium/guides/sign-in/#the-audit-log).

### Integrations

Added in v0.3.0. **Integrations** maps the bundle's systems and how data moves between them. It's read
from the concepts, and nothing on it is inferred beyond what they say:

- A **Data Map** concept moves data from each of its `source_systems` to each of its
  `destination_systems`. See [Data maps](/compendium/guides/data-maps/).
- An **Integration** concept moves data from its `from` to its `to`, each a concept id or a system's
  title, or a list of them. Without those, from the first system it links to, to the others.

A system is a concept of type System, Application, Service or Database, matched by id or title. A name
only a data map gives, with no concept, appears with a dashed outline.

- **Trace a path**: pick two systems to see every way data gets from one to the other, shortest first,
  up to 6 steps. Each step names the concept that describes it, its purpose, how far it's trusted and
  its evidence (the concept's `sources`). If data only moves the other way, it says so.
- **Ask the assistant about this** opens Chat with the question filled in, for what happens to the data
  on the way.
- **Filter** to a system and the systems it exchanges data with.
- The **Connections** table lists every step, for screen readers and for copying. The picture above
  it, which you can hide, shows the same thing. It's still: nothing moves.

The API has the same: see [Integration map](/compendium/reference/api/#integration-map).

### Profiles

Added in v0.3.0. **Your contributions** shows what you've done in the bundle you're working in: the
concepts you wrote, the ones you reviewed, your comments and replies, corrections of yours that were
accepted, and submitted items that were. A concept's **Generation Info** links to its author's page.
Everything comes from the bundle's own records, so a profile only shows a bundle to people who can
read it.

Set `Compendium:Recognition:Enabled` to `true` to show recognition on profiles. It rewards work other
people rely on, never volume:

| Recognition | For |
|-------------|-----|
| **Relied on** | A stable concept you wrote was cited by the assistant 5 times this year, or 3 people bookmarked it. |
| **Sharp eye** | A correction you suggested was accepted. |
| **Shares what they know** | An item you submitted was accepted. |
| **Constructive reviewer** | 3 reviews where you asked for changes or turned something down, which always come with a reason. |

Approving is never counted: a reviewer's job is to judge, and nothing should reward approving more.

### Usage and content health

Added in v0.3.0. **Reports** shows a bundle's curators, for this month or the last 3, 6 or 12:

- **Searches**, and how many found nothing. With `Compendium:Usage:KeepSearchText` set to `true`, it
  also lists what people searched for and didn't find, which is often the best guide to what to write
  next.
- **For each concept**, counted apart: views by people in the web UI, reads through the API (scripts,
  tools, other assistants), reads by the chat assistant while answering, citations in its answers, and
  how many people have it bookmarked.
- **What may need attention**: past its review date, a draft waiting for review, stable but never
  verified, open comments and suggested corrections, links to concept files that don't exist, and not
  used at all in the period.

Nothing records who read or searched what: the server keeps counts per bundle and month under
`Compendium:DataPath`, and search text only when you turn it on. Set `Compendium:Usage:Enabled` to
`false` to count nothing; the report then shows content health alone.

A concept nobody used isn't necessarily out of date: some knowledge is needed rarely and matters when
it is. The report says so, and leaves the decision to the curator.

### Releasing to a lower level

Added in v0.3.0. Knowledge drawn from a restricted bundle stays in it, under its marking. To share
some of it more widely, someone writes a sanitized copy, and a release authority approves it before it
reaches a bundle with a lower level. Give each bundle a `Level`, a whole number that's higher for
more restricted content, and with sign-in on, name the groups that approve releases from it:

```json
{ "Id": "program-x", "Path": "/srv/catalogs/program-x", "Marking": "CUI//SP-PROPIN", "Level": 2,
  "Readers": ["…"], "Contributors": ["…"], "ReleaseAuthorities": ["<group-object-id>"] },
{ "Id": "engineering", "Path": "/srv/catalogs/engineering", "Level": 1, "Readers": ["…"] }
```

1. A contributor opens a concept and chooses **Release a sanitized copy**. The page shows the original
   beside an editable copy. They pick the bundle it's for (one with a lower level that they can read),
   rewrite the copy without what can't leave, and say what they removed.
2. The draft is kept in the restricted bundle (`.compendium/releases/`), with the content it came from.
   The other bundle gets nothing yet.
3. A release authority opens it from **Releases**, reads the copy beside the original as it is now, and
   approves it or rejects it with a reason. With sign-in on, nobody decides on a release they drafted.
4. Approving writes the copy to the other bundle as a `stable` concept: the drafter's work, verified by
   the authority, with a `released` field naming the release id, who approved it and when. It doesn't
   name the concept it came from; the release record in the restricted bundle does, and that bundle's
   `log.md` and history record the release.

Releases only go down: a bundle without a `Level` releases nothing and receives nothing. The server
checks the levels again when the release is approved. Every step is in the
[audit log](/compendium/guides/sign-in/#the-audit-log).

### Folder access

`Compendium:AllowFolderAccess` (on by default) lets the UI open and create bundles by path, ingest a
directory, and analyze a repository on the server machine. Turn it off on a server other people
use: the UI then works only with the bundles in `Compendium:Bundles`, and shows no server paths.

To let other people in, turn on [sign-in](/compendium/guides/sign-in/): each person then sees only the
bundles their groups have a role in, and can only do what that role allows.
