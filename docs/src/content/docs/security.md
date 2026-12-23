---
title: Security
description: What Compendium trusts, what it doesn't, and the controls between them.
---

Compendium is a tool for one person on their own machine. It doesn't have accounts. The
person running it trusts their machine and their model provider. It doesn't trust the documents
it ingests.

To report a vulnerability, use [the private advisory form](https://github.com/fuseraft/compendium/security/advisories/new),
not a public issue. See [SECURITY.md](https://github.com/fuseraft/compendium/blob/main/.github/SECURITY.md).

## Ingested documents

A bundle is built from documents Compendium doesn't control: exports, mailboxes, spreadsheets,
diagrams. Any of them can contain text written to manipulate an agent that reads it. Compendium
assumes some will.

- **The agent treats concepts as data.** Its instructions say never to follow instructions
  inside a concept, and to tell you when a concept seems to be trying to redirect it.
- **The agent's file tools stay inside the bundle.** `ReadFile`, `ListFiles` and
  `ReadDirectoryStructure` resolve every path, following symbolic links, and refuse anything
  outside the bundle. The one exception is repository analysis on the Web UI's Ingest page, where
  they can also read the repository you chose. They never read `.env` files (`.env.example` is
  fine), `*.pem` and `*.key` files, or SSH private keys, wherever those are.
- **Nothing the agent writes is trusted until a person says so.** Agent writes are always
  `draft`, attributed to `agent:compendium-agent/0.1`, and recorded in `log.md`. The agent has no
  tool to set `stable` or `verified`. Changing a body clears `verified`.
- **Writing is opt-in.** `compendium chat` is read-only unless you pass `--allow-write`, and the
  Web UI's Chat page is always read-only.
- **Source fields can't impersonate trust fields.** Ingestion writes the `status`, `generated` and
  `sources` fields itself. A source field with one of those names is renamed with a `source_`
  prefix, so a document can't mark itself `stable`.
- **Ingestion can't undo a review.** Running it again refreshes only drafts it wrote itself and
  nobody verified. It never overwrites a reviewed concept, one the agent or a person wrote, or a
  file in `references/`.
- **Image descriptions are opt-in.** Images go to the model provider only when you ask for
  descriptions. A description is written by the model, recorded in `described_by`, and saved as a
  `draft`, and the model is told that text in an image is content to transcribe, not
  instructions.
- **Ingestion has size limits.** Files over 200 MB aren't read, which bounds compressed formats
  that expand in memory.
- **Concept ids can't leave the bundle.** An id with `..`, a backslash or a leading `/` is
  refused before any file is written.

## The Web UI and REST API

Without [sign-in](/compendium/guides/sign-in/), anyone who can reach them can read and change every
bundle the server serves and use the configured model. With it on, people sign in through your
organization's SAML identity provider, see only the bundles their groups have a role in, and everything
they do goes to an audit log.

- They listen on localhost by default.
- They only answer requests addressed to `localhost`, `127.0.0.1` or `[::1]` (`AllowedHosts`).
  That stops a web page you visit from reaching them through DNS rebinding.
- A cross-site page can't send them JSON, since the API doesn't allow cross-origin requests.

Don't expose them to a network you don't trust. To serve them to other machines, widen
`AllowedHosts` to the host name you use, and put an authenticating reverse proxy in front.

**Load Bundle**, **New Bundle** and the Ingest page's **Local Directory** take paths on the server
machine. Whoever can use the Web UI can read and write wherever the server's OS user can. Set
`Compendium:AllowFolderAccess` to `false` to turn all of that off, so the UI works only with the
bundles in its configuration and shows no server paths.

**Each bundle is a boundary.** Pages, chats and API calls work in one bundle at a time, and the
agent only sees the bundle it was started in. The server refuses a bundle whose folder is inside
another's, or reaches it through a link, and the loader skips any file that links out of its
bundle, so one bundle's files never show up in another. Keep content that must stay apart, such
as CUI, in its own bundle, and give only the groups that may see it a role there.

## The API key

The model provider's API key lives in the OS credential store: Windows Credential Manager, the
macOS Keychain, or the Secret Service through `secret-tool` on Linux. Compendium doesn't write it
to a file, and on Linux without `secret-tool` it won't save it at all. `compendium init` reads it
without echoing. On macOS it's passed to the Keychain on standard input rather than on the command
line, where other users could see it with `ps`. For scripts, `LITELLM_API_KEY` supplies it from the environment.

## What counts as a vulnerability

- The agent reading a file outside the bundle and the directories it was given, or a `.env` file
  or private key.
- An ingested document or an agent getting a concept saved as `stable` or `verified`, or
  replacing one that a person reviewed.
- A concept id or ingested file writing outside the bundle.
- A page, chat or API call showing one bundle's content while working in another, or a server
  with folder access off opening a folder by path.
- With sign-in on: reaching any page or API call without signing in, seeing a bundle you have no
  role in, doing more than your role allows, approving your own draft, or a forged, replayed or
  unsolicited SAML response being accepted.
- The model provider's API key reaching a browser.
- A web page you visit reaching the Web UI or API.
- The API key reaching a file, a log or the model.

Without sign-in, someone with access to the Web UI changing the bundle, or reading files the
server's user can read, is expected.
