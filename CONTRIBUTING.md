# Contributing to Compendium

Contributions are welcome: a bug fix, a new file format, a better answer from the agent, or a clearer page of docs. If you're unsure whether something fits, open an issue first.

---

## Prerequisites

- [.NET 10 SDK](https://dot.net) (`global.json` pins the feature band)
- Git
- Node.js 24, only to preview the docs site

## Getting oriented

| Project | What's in it |
|---------|--------------|
| `src/Compendium.Okf` | Reading bundles, writing concepts and `log.md`, scaffolding new bundles |
| `src/Compendium.Ingest` | `IngestionPipeline`, `ConceptBuilder`, and one extractor per file format in `Extractors/` |
| `src/Compendium.Agent` | The system agent, its tools (`CompendiumTools`), `ReadRoots`, model settings and OS key stores |
| `src/Compendium.Cli` | The `compendium` commands, one class each |
| `src/Compendium.Web` | The Blazor Server UI (`Components/Pages/`) and the REST API (`Controllers/`) |
| `tests/<Project>.Tests` | xUnit tests, one file per class under test |
| `catalog/sample` | A small sample bundle the tests and the Web UI use |
| `docs/` | The docs site (Astro + Starlight), published to [fuseraft.ai/compendium](https://fuseraft.ai/compendium/) |

[How Compendium works](https://fuseraft.ai/compendium/design/) explains the design.

## Build

```bash
./build.sh                          # Clean, Restore, Build, Test, PublishCli (to bin/cli/)
./build.sh --target=Test            # build and run every test project under tests/
./build.sh --target=PublishWeb      # the Web UI, to bin/web/
./build.sh --target=Lint            # dotnet format --verify-no-changes
./build.sh --target=PublishCli --runtime=linux-x64   # self-contained single binary
```

On Windows, `.\build.ps1 -Target Test` and so on. The build script finds test projects by globbing `tests/**/*.csproj`; add new projects to `Compendium.slnx` too, for the IDE.

To run things from source:

```bash
dotnet run --project src/Compendium.Cli -- chat --bundle catalog/sample
dotnet run --project src/Compendium.Web          # http://localhost:5050, sample bundle loaded
```

To preview the docs: `cd docs && npm ci && npm run dev`.

## Tests

```bash
./build.sh --target=Test
dotnet test tests/Compendium.Okf.Tests           # one project
```

- One test file per class: `ConceptWriterTests.cs` tests `ConceptWriter.cs`.
- Tests that write copy `catalog/sample` into a temp directory and delete it afterwards; never write into `catalog/sample`.
- No test calls a model. The agent's tools are tested directly on `CompendiumTools`.
- New extractors get a test with a small fixture in `tests/Compendium.Ingest.Tests/Fixtures/`, or one built in the test (see `VsdxExtractorTests`).
- A security check, such as a path that must be refused, gets a test that fails when the check is removed.

CI runs the tests on Linux, macOS and Windows.

## Contribution workflow

1. Fork the repository and create a branch from `main`.
2. Make your change, with tests.
3. Run `./build.sh --target=Test` and `./build.sh --target=Lint`.
4. Update the docs in `docs/src/content/docs/` if behavior changed.
5. Open a pull request and fill in the template.

## Common changes

### A new file format

1. Add `src/Compendium.Ingest/Extractors/<Format>Extractor.cs` implementing `IDocumentExtractor`. Return one `ExtractedRecord` per concept: a title, the text, and any fields worth putting in frontmatter.
2. Register its extension in `IngestionPipeline.ExtractorsByExtension`.
3. Add `tests/Compendium.Ingest.Tests/Extractors/<Format>ExtractorTests.cs`.
4. Add a row to `docs/src/content/docs/reference/formats.md`.

Extractors don't call a model and don't write files: the pipeline does the writing.

### A new agent tool

1. Add a public method to `CompendiumTools` with `[Description]` attributes on it and its parameters. The agent reads those descriptions.
2. Register it in `CompendiumAgentFactory`, among the read tools or the write tools (`--allow-write` only).
3. Test it in `tests/Compendium.Agent.Tests/CompendiumToolsTests.cs`.
4. Add it to the tool tables in `docs/src/content/docs/guides/chat.md`.

### A Web UI page

Add `src/Compendium.Web/Components/Pages/<Name>.razor`, link it from `Components/Layout/NavMenu.razor`, and describe it in `docs/src/content/docs/guides/web-ui.md`.

## Code conventions

`.editorconfig` has the details: Allman braces, file-scoped namespaces, `_camelCase` private fields, `var` when the type is apparent. Comments say *why*, not *what*; keep them short.

## Commit messages

```
<type>(<scope>): <short imperative summary>
```

Types: `feat`, `fix`, `chore`, `docs`, `refactor`, `test`. Scope is optional: `cli`, `web`, `agent`, `ingest`, `okf`, `docs`. Keep the subject under 72 characters, and use the body for the *why*.

```
feat(ingest): read .pptx slides as one concept each
fix(okf): drop verified when a concept's body changes
```

## Invariants you must not break

**Drafts until a person says otherwise.** Everything ingestion and the agent write has `status: draft`. The agent has no way to set `stable` or `verified`. Changing a body sets `draft` and removes `verified`.

**Provenance.** Every write records its actor in `generated.by`. Every write through `ConceptWriter` appends to `log.md`. Ingested concepts point `sources` at a copy in `references/`.

**Trust fields can't be forged.** Source metadata never overwrites `type`, `title`, `description`, `tags`, `status`, `generated` or `sources` (`ConceptBuilder.ReservedKeys`).

**The agent's file tools stay in their roots.** `ReadFile`, `ListFiles` and `ReadDirectoryStructure` resolve every path through `ReadRoots`, which allows only the bundle and directories passed in explicitly, and never secret files. Any new tool that touches the filesystem goes through it too.

**Ingestion never undoes a review.** Re-ingesting refreshes only unreviewed imports; a reviewed or hand-written concept is kept and reported, and files in `references/` are never overwritten.

**Ids stay in the bundle.** Concept ids are validated by `ConceptWriter` before any path is built from them.

**Bundles stay OKF.** A bundle must be readable without Compendium. Compendium-only data goes in `.compendium/`, never in a shape that breaks OKF.

## Reporting bugs

Use the [bug report template](https://github.com/fuseraft/compendium/issues/new/choose). For a security problem, use [a private advisory](https://github.com/fuseraft/compendium/security/advisories/new) instead.

## License

By contributing, you agree that your contributions are licensed under the [Apache License 2.0](LICENSE).
