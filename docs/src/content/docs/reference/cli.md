---
title: CLI
description: Every compendium command and option.
---

```text
compendium init
compendium new <path>
compendium ingest --source <file-or-dir> --bundle <path> [--type <ConceptType>] [--describe-images]
compendium chat [--bundle <path>] [--allow-write]
compendium list --bundle <path> [--type <type>] [--status <status>] [--tag <tag>] [--format text|json]
compendium --version
```

Run `compendium` with no command to print this list.

## `compendium init`

Configures the model provider, interactively. It asks for:

1. the provider's base URL, such as `https://litellm.example.com` or `http://localhost:11434/v1`;
2. the API key, typed without echo;
3. the model. If the provider answers `GET <base URL>/models`, you pick from that list by number
   or id; otherwise you type an id.

Run it again to change any of them: press Enter to keep the value in brackets. It saves the URL
and model to `~/.compendium/llm-config.json` and the key to the OS credential store. The Web UI
uses the same settings. See [Configuration](/compendium/reference/configuration/).

## `compendium new`

```bash
compendium new my-catalog
```

Creates a bundle at the path: `index.md`, `log.md`, `references/`, a bundle spec in
`.compendium/config.json` with the `System`, `Process` and `Integration` types, and an example
concept in `systems/`. It fails if the path already exists and isn't empty. See [Bundles and concepts](/compendium/guides/bundles/).

## `compendium ingest`

```bash
compendium ingest --source ~/exports/wiki --bundle my-catalog --type Document
```

| Option | Meaning |
|--------|---------|
| `--source` | A file, or a directory read recursively. Required. |
| `--bundle` | The bundle to write into. Required. |
| `--type` | The concept type for every concept this run writes. Default `Document`. |
| `--describe-images` | Have the [configured model](/compendium/reference/configuration/) describe each image. Each image is sent to your model provider. See [Describing images](/compendium/guides/ingestion/#describing-images). |

Prints how many files it processed and concepts it created or refreshed, then any existing
concepts it kept unchanged and any skipped or failed files. Running it again refreshes only
unreviewed imports. See [Ingesting again](/compendium/guides/ingestion/#ingesting-again).

## `compendium chat`

```bash
compendium chat --bundle my-catalog --allow-write
```

| Option | Meaning |
|--------|---------|
| `--bundle` | The bundle to talk about. Required, except in a source checkout, where it defaults to `catalog/sample`. |
| `--allow-write` | Let the agent create concepts, replace bodies, add links and flag concepts. Everything it writes is a draft. |

Type a question at the `>` prompt. `exit` or an empty line ends the session. See [Chat](/compendium/guides/chat/).

## `compendium list`

```bash
compendium list --bundle my-catalog --status draft --type System
compendium list --bundle my-catalog --tag finance --format json
```

| Option | Meaning |
|--------|---------|
| `--bundle` | The bundle to list. Required. |
| `--type` | Only concepts of this type. |
| `--status` | Only concepts with this status: `draft`, `stable` or `deprecated`. |
| `--tag` | Only concepts with this tag. |
| `--format` | `text` (default), one line per concept with its id, title and status, or `json`, an array of each concept's frontmatter plus its `id`. |

Filters match regardless of case, and combine.

## `compendium search`

```bash
compendium search payment settlement --bundle my-catalog
compendium search refunds --bundle my-catalog --type Process --format json
```

| Option | Meaning |
|--------|---------|
| `--bundle` | The bundle to search. Required. |
| `--type` | Only concepts of this type. |
| `--limit` | How many results, best first. Defaults to 10. |
| `--format` | `text` (default), each result with its id, title, trust and the passage that matched, or `json`, with `status`, `trust`, `stale`, `score` and `matched` words too. |

Everything that isn't an option is the search. See [how search ranks](/compendium/guides/chat/#how-search-ranks).
Added in v0.3.0.

## `compendium index`

```bash
compendium index --bundle my-catalog
compendium index --bundle my-catalog --folder systems
compendium index --bundle my-catalog --write
```

| Option | Meaning |
|--------|---------|
| `--bundle` | The bundle. Required. |
| `--folder` | The folder to show. Defaults to the bundle root. |
| `--write` | Write an `index.md` into every folder that has none, and refresh the ones Compendium wrote. An `index.md` a person wrote is left alone. |

Without `--write` it prints the folder's index, with each concept's trust. See
[Indexes](/compendium/guides/bundles/#indexes). Added in v0.3.0.

## `compendium --version`

Prints the version.

## Exit codes

`0` on success. `1` when an option is missing or wrong, the source or bundle isn't there, the
model isn't configured, or the key can't be saved. `compendium ingest` exits `0` even when some
files fail: check its output.
