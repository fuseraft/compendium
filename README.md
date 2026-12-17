# Compendium

[![CI](https://github.com/fuseraft/compendium/actions/workflows/ci.yml/badge.svg)](https://github.com/fuseraft/compendium/actions/workflows/ci.yml)
[![License: Apache 2.0](https://img.shields.io/github/license/fuseraft/compendium)](LICENSE)

Turn the documents your organization already has into a knowledge catalog an agent can answer from and help keep current. Every concept is a plain markdown file in the [Open Knowledge Format](https://github.com/GoogleCloudPlatform/knowledge-catalog/blob/main/okf/SPEC.md) (OKF), so the catalog lives in git, diffs like code, and reads fine without Compendium.

**Documentation: [fuseraft.ai/compendium](https://fuseraft.ai/compendium/)**

---

## Quick start

```bash
curl -fsSL https://raw.githubusercontent.com/fuseraft/compendium/main/install.sh | bash   # Linux/macOS

compendium init                                        # model provider, API key, model
compendium new my-catalog                              # a new OKF bundle
compendium ingest --source ~/exports --bundle my-catalog
compendium chat --bundle my-catalog                    # ask about it
```

On Windows: `irm https://raw.githubusercontent.com/fuseraft/compendium/main/install.ps1 | iex`. Compendium works with any OpenAI-compatible provider: a LiteLLM proxy, OpenAI, or a local Ollama. See the [quick start](https://fuseraft.ai/compendium/start/quickstart/).

---

## What it does

- **[Bundles](https://fuseraft.ai/compendium/guides/bundles/).** A bundle is a directory of markdown concepts with YAML frontmatter: provenance in `sources`, trust in `generated` and `verified`, lifecycle in `status`, and every change in `log.md`. There's no database.
- **[Ingestion](https://fuseraft.ai/compendium/guides/ingestion/).** Point it at a folder of PDFs, Word, PowerPoint and Excel files, web pages, CSV, JSON, XML, email (`.eml`, `.msg`, `.ost`), draw.io and Visio diagrams, Archi models, or images (which the model can describe). It writes one concept per document, row, message or element, and keeps each original in `references/`. [Data maps](https://fuseraft.ai/compendium/guides/data-maps/) become one concept per integration, with source and destination systems.
- **[The agent](https://fuseraft.ai/compendium/guides/chat/).** Ask about your systems, processes and integrations. It answers from the bundle, cites the concepts it used, and tells you when one hasn't been reviewed. With `--allow-write` it creates, edits, links and flags concepts.
- **[Review](https://fuseraft.ai/compendium/guides/review/).** Everything ingestion and the agent write is a `draft`. Only a person promotes a concept to `stable`, and an edit sends it back to `draft`.
- **[Web UI](https://fuseraft.ai/compendium/guides/web-ui/) and [REST API](https://fuseraft.ai/compendium/reference/api/).** Browse, ingest, chat and review in the browser, or read and write concepts over JSON.

Concepts come from documents Compendium doesn't control, so it assumes some will try to steer the agent. The agent's file tools can't leave the bundle, and nothing it writes counts until a person reviews it. Read [Security](https://fuseraft.ai/compendium/security/) before you let anyone else reach the Web UI.

Today Compendium reads files. Knowledge in SharePoint, Confluence or a wiki gets in through an export or a synced folder; connectors that read those systems directly are the plan, not yet built. See [How Compendium works](https://fuseraft.ai/compendium/design/).

---

## Building

You need the [.NET 10 SDK](https://dot.net).

```bash
./build.sh                                       # build, test, publish the CLI to bin/cli/
./build.sh --target=Test                         # build and test
./build.sh --target=PublishWeb                   # the Web UI, to bin/web/
./build.sh --target=PublishCli --runtime=linux-x64   # a self-contained single binary
dotnet run --project src/Compendium.Web          # the Web UI on http://localhost:5050
```

On Windows, `.\build.ps1 -Target Test` and so on. The version comes from the latest `v*` git tag. CI builds and tests on Linux, macOS and Windows; pushing a `v*` tag publishes a GitHub release with CLI archives for linux-x64, linux-arm64, osx-x64, osx-arm64 and win-x64, and Web UI archives for linux-x64 and win-x64.

The docs site is in `docs/`: `npm ci && npm run dev` there to preview it. See [CONTRIBUTING.md](CONTRIBUTING.md) to send a change, and [SECURITY.md](.github/SECURITY.md) to report a vulnerability.

---

## License

Apache 2.0 — see [LICENSE](LICENSE).
