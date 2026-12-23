# AGENTS.md — Compendium

Guide for AI coding assistants working in this repository. Read this before making changes.

---

## Build and test

```bash
./build.sh --target=Test   # build + run every test project (Linux/macOS)
.\build.ps1 -Target Test   # same on Windows
./build.sh --target=Lint   # dotnet format --verify-no-changes
dotnet test Compendium.slnx
```

All tests must pass before committing. No test calls a model: agent tools are tested directly on `CompendiumTools`. Don't use `dotnet test --no-build` on a fresh change.

Docs: `cd docs && npm ci && npm run build`. The build fails on a broken page; check internal links by hand when you move one.

---

## Repository layout

```
src/
  Compendium.Okf/      BundleLoader, OkfParser, Links, ConceptWriter, ConceptLog, BundleConfig, BundleScaffold
  Compendium.Ingest/   IngestionPipeline, ConceptBuilder, Extractors/ (one IDocumentExtractor per format)
  Compendium.Agent/    CompendiumAgentFactory, CompendiumTools, ReadRoots, Storage/ (LLM config), KeyStore/
  Compendium.Cli/      Program.cs + one *Command class per command; binary name `compendium`
  Compendium.Web/      Blazor Server pages, ConceptsController (REST API), Services/
tests/<Project>.Tests/ xUnit, one file per class under test
catalog/sample/        sample bundle used by tests and the Web UI; never write into it from a test
docs/                  Astro + Starlight site → fuseraft.ai/compendium (pages in src/content/docs/)
```

---

## Invariants

**Drafts until a person says otherwise.** Ingestion and agent writes are always `status: draft`. The agent has no tool that sets `stable` or `verified`; only `ConceptWriter.UpdateStatus` from the Web UI (actor `user:web-ui`) or the REST API does. `ConceptWriter.UpdateBody` sets `draft` and removes `verified`. Never weaken any of this.

**Provenance.** Every write sets `generated: { by: <actor>, at: <utc> }`. Actors: `process:compendium-ingest/0.1`, `agent:compendium-agent/0.1`, `process:compendium-api/0.1`, `user:web-ui`, and `human:<name>` for a signed-in user. Every `ConceptWriter` write appends to `log.md` via `ConceptLog`.

**Source content is untrusted.** `ConceptBuilder.ReservedKeys` stops source metadata from overwriting trust fields. The agent's instructions tell it to treat concept content as data. Keep both.

**File tools stay in their roots.** Every agent tool that reads the filesystem resolves the path through `ReadRoots.TryResolve`: the bundle, plus roots passed explicitly to `CompendiumTools` (only the Web UI's repository analysis does). Links are followed before the check; secret files (`.env*` except `.env.example`, `*.pem`, `*.key`, SSH keys) are refused. A new filesystem tool that bypasses `ReadRoots` is a security bug.

**Ingestion never undoes a review.** `IngestionPipeline` replaces an existing concept only when it's an unreviewed import (`draft`, `generated.by` ingest, no `verified`); anything else is reported in `KeptConcepts`. Files in `references/` are never overwritten. Each run logs one **Ingestion** entry.

**Ids stay in the bundle.** Build concept paths only through `ConceptWriter.ValidateId`.

**Bundles stay OKF.** A bundle must read correctly without Compendium. Compendium-only data lives in `.compendium/`.

**Sign-in is opt-in.** Without `Compendium:Auth:Mode` the Web UI is single-user, and `AllowedHosts` defaults to loopback names (DNS-rebinding defense); don't widen the default. With `Saml`, every endpoint needs a signed-in user (fallback policy) except `/saml/*`, static assets and the pages marked `[AllowAnonymous]`; roles come from `MembershipAccessPolicy`; writes are attributed to `AuthClaims.Actor` (`human:<name>`); nobody approves their own draft (`BundleService.CanApprove`); and `AuditLog` records reads, writes and refusals. `AuthSettings.Validate` refuses settings that would protect nothing. Settings are administrator-only and the saved API key never goes to the browser.

**A bundle is a security boundary.** The Web UI serves the bundles in `BundleCatalog` (`Compendium:Bundles`). Every page goes through the scoped `BundleService` and every API call through `BundleAccess`, which applies `IBundleAccessPolicy`; a bundle the user can't read answers exactly like one that doesn't exist. A page, chat or agent works in one bundle at a time. `BundleCatalog` refuses overlapping bundle folders (links resolved), and `BundleLoader` skips files that link out of the bundle. With `Compendium:AllowFolderAccess` off, nothing in the UI may take a server path. Reading or writing a bundle without going through these is a security bug.

---

## Conventions

- C# style per `.editorconfig`: Allman braces, file-scoped namespaces, `_camelCase` private fields.
- Comments explain *why*, never *what*. One-line `<summary>` at most; no multi-paragraph docstrings.
- Agent tool descriptions (`[Description]`) are what the model reads: keep them accurate and specific.
- Tests: `Assert.Contains` on the shortest unique substring of a message. Build bundles in temp dirs copied from `catalog/sample`. A security check gets a test that fails when the check is removed.
- Docs describe only what ships. Mark anything planned as planned. Verify a claim against the code (or by running it) before writing it.
- Commits: `<type>(<scope>): <summary>`, types `feat`, `fix`, `chore`, `docs`, `refactor`, `test`.

---

## When you change…

| Change | Also update |
|--------|-------------|
| A file format | `IngestionPipeline.ExtractorsByExtension`, an extractor test, `docs/.../reference/formats.md` |
| An agent tool | `CompendiumAgentFactory` (read or write list), `CompendiumToolsTests`, `docs/.../guides/chat.md` |
| A CLI command or option | `Program.cs` usage text, `docs/.../reference/cli.md` |
| A REST endpoint | `Compendium.Web.Tests`, `docs/.../reference/api.md` |
| Frontmatter written by Compendium | `docs/.../guides/bundles.md` |
| Security behavior | `.github/SECURITY.md`, `docs/.../security.md` |
| A page that reads or writes a bundle | Use `BundleService` (call `InitializeAsync` first), never a path from the browser unless `AllowFolderAccess`; check `Can(role)` before a write, attribute it to `BundleService.Actor`, and `Audit` it |
| An API action | Pass the role it needs and an audit action to `TryGetBundle`; `SignInTests` |
| A Web setting | `docs/.../reference/configuration.md` |
| History and restore | `BundleHistory` (git CLI, commits only the touched paths, author = actor) and `ConceptWriter.Restore` in `Compendium.Okf`; every `ConceptWriter` write and ingestion run goes through `BundleHistory.Exclusive`; `HistoryController`, `Components/History/`; `docs/.../guides/review.md#history` |
| Comments and corrections | `ConceptComments` in `Compendium.Okf` (JSON under `.compendium/comments/`, never `.md`: the loader reads every `.md` as a concept); `CommentsController`, `Components/Comments/`; `docs/.../guides/review.md#comments-and-corrections` |
| Submissions and forms | `Submissions` and `BundleForm` in `Compendium.Okf` (JSON under `.compendium/submissions/` and `.compendium/forms/`); accepted items are the submitter's work approved by the reviewer, and a draft is never approved along with them; `SubmissionsController`, `Pages/Submit.razor`, `SubmissionList.razor`, `SubmissionView.razor`; `docs/.../guides/submissions.md` |
| Integration explorer | `IntegrationMap` in `Compendium.Okf` (edges from Data Map `source_systems`/`destination_systems` and Integration `from`/`to` or link order; `Paths`, `Around`, `Columns`); `MapController` (`/api/map`, `/api/map/path`), `Pages/Map.razor` (list first, still SVG, chat prefill via `/chat?q=`) |
| Profiles and recognition | `ContributionProfile` in `Services/Profiles.cs` (read from concepts' `generated`/`verified`, comments, submissions, usage, bookmarks; recognition opt-in via `Compendium:Recognition:Enabled`, never counts approvals); `Pages/Profile.razor` (`/profile`, `/people/{actor}`) |
| Usage reports | `UsageStore` (`Services/Usage.cs`: counts per bundle and month, no identities; people, API, assistant reads and citations apart) fed from `ConceptView`, `Home` search, `Chat` and `ConceptsController`; `ContentReport` (attention signals, incl. `Links.BrokenLinks`); `ReportsController`, `Pages/Reports.razor` (Curator) |
| Bookmarks | `BookmarkStore` in `Compendium.Web/Services/Bookmarks.cs` (server-side under `Compendium:DataPath`, per bundle and per user, file names hashed; sharing by actor name, read-only); `BookmarksController`, `Components/Bookmarks/BookmarkBar.razor`, `Pages/Saved.razor` |
| Sanitized releases | `Releases` in `Compendium.Okf` (records in the source bundle's `.compendium/releases/`; approve locks both bundles via `BundleHistory.Exclusive(roots)`); bundle `Level` and `ReleaseAuthorities` in `BundleCatalog`; `BundleAccess.ReleaseTargets` (lower level, readable by the drafter); `ReleasesController`, `Pages/ReleaseNew.razor`, `ReleaseList.razor`, `ReleaseView.razor`; docs in `guides/web-ui.md#releasing-to-a-lower-level` |
| Search, indexes or trust | One implementation each in `Compendium.Okf` (`ConceptSearch`, `BundleIndex`, `ConceptTrust`, `Links.Backlinks`), used by the agent, Web UI, API and CLI alike; no embeddings or vector store; `docs/.../guides/chat.md#how-search-ranks` |
| A NuGet package | Keep `Microsoft.Agents.AI*` and `OpenAI` in step (Dependabot groups them) |

---

## What not to do

- Don't let anything but a person's action set `stable` or `verified`.
- Don't give the agent's tools a path that hasn't been through `ReadRoots`.
- Don't write the API key to a file or log; it lives in the OS key store (`KeyStore/`).
- Don't add a database, cache or index that a bundle edited by hand would disagree with.
- Don't commit `catalog/intcat/`, `catalog/datamaps/` or `PRIVATE.md` (git-ignored on purpose).
