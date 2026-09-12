# CLI Reference

The Compendium CLI provides command-line tools for initializing configuration, creating bundles, ingesting documents, listing concepts, and interacting with the system agent through chat.

## Installation

See [Installation Guide](../getting-started/installation.md) for build and setup instructions.

## Available Commands

Compendium currently supports five core commands:

```bash
compendium init                                              # Configure your model provider
compendium new <path>                                        # Create a new OKF bundle
compendium chat --bundle <path>                              # Chat with the Compendium agent
compendium ingest --source <path> --bundle <path> [--type <Type>]  # Convert source documents into OKF concepts
compendium list --bundle <path> [options]                    # List concepts in a bundle
```

## Commands

### `init`

Initialize Compendium configuration interactively.

```bash
compendium init
```

Prompts for:
- **Provider base URL** — the OpenAI-compatible API endpoint
- **API key** — entered masked; leave blank to keep the existing key when
  reconfiguring
- **Model** — a numbered pick-list fetched from the provider's `/models`
  endpoint, or type a model id directly if that fetch fails

There's no separate overwrite flag — re-running `init` shows your current
values as defaults, so it doubles as "reconfigure."

Configuration is saved to the same store the Web UI's Settings page
(`/settings`) reads and writes: `~/.compendium/llm-config.json` for the
base URL and model, and the OS credential store (Windows Credential
Manager, macOS Keychain, or `secret-tool` on Linux) for the API key —
never plaintext on disk. If no keychain is reachable, `init` exits with an
error pointing you at `LITELLM_API_KEY` instead. Whichever one you
configure through — `init` or the Web UI — the other picks it up
automatically; there's no config file for you to edit directly.

#### Example

```bash
$ compendium init
Compendium setup — configure your model provider.

Provider base URL: https://api.openai.com/v1
API key: ****************
Available models:
  1. gpt-4-turbo-preview
  2. gpt-4
  3. gpt-3.5-turbo
Model (number or id): 1

Saved to /home/you/.compendium/llm-config.json (API key in Windows Credential Manager).
This also configures the Web UI — no separate setup needed there.
Run `dotnet run --project src/Compendium.Cli -- chat` to start.
```

---

### `new`

Create a new OKF bundle.

```bash
compendium new <path>
```

Scaffolds:

- `.compendium/config.json` — a starter spec declaring `System`, `Process`,
  and `Integration` concept types in `"propose"` mode (see
  [OKF: Bundle Spec](../features/okf.md#bundle-spec-compendiumconfigjson))
- `index.md` — a short orientation page
- `log.md` — the bundle's provenance log
- `references/` — empty, for source documents you later ingest
- `systems/example-system.md` — a seed concept showing the expected
  frontmatter shape; replace or delete it

Fails without writing anything if `<path>` already exists and is not empty.

#### Example

```bash
$ compendium new my-catalog
Created bundle at '/home/you/my-catalog'.

Next steps:
  cat my-catalog/index.md
  compendium ingest --source <path> --bundle my-catalog   # grow it from source docs
  compendium chat --bundle my-catalog                     # or start chatting with it
```

---

### `ingest`

Transform source documents into OKF concepts.

```bash
compendium ingest --source <path> --bundle <path> [options]
```

#### Required Arguments

- `--source <path>` — File or directory to ingest
- `--bundle <path>` — Target OKF bundle directory

#### Options

```bash
--type <string>        Concept type recorded in frontmatter, and the name
                        of the folder concepts are written into (lowercased,
                        spaces→hyphens, pluralized). Default: Document
```

A directory passed to `--source` is always walked recursively; there's no
`--recursive`, `--overwrite`, or `--dry-run` flag today — re-ingesting the
same source writes new concept files rather than updating in place.

#### Examples

```bash
# Ingest a single file
compendium ingest --source docs/arch.pdf --bundle my-catalog

# Ingest directory with specific type
compendium ingest --source datamaps/ --bundle my-catalog --type "Data Map"
```

#### Output

```
$ compendium ingest --source docs/ --bundle my-catalog
Processed 150 file(s), wrote 142 concept(s) to my-catalog
Skipped 5 unsupported file(s):
  - docs/notes.txt.bak
  - docs/archive.zip
  ...
Failed to ingest 3 file(s):
  - docs/corrupt.pdf: <error message>
  ...
```

The "Skipped" and "Failed" blocks only print when there's something to
report.

---

### `list`

List concepts in an OKF bundle, optionally filtered by type, status, or tag.

```bash
compendium list --bundle <path> [options]
```

#### Required Arguments

- `--bundle <path>` — OKF bundle directory to load

#### Options

```bash
--type <string>        Filter by concept type (case-insensitive), e.g. System
--status <string>      Filter by status (case-insensitive), e.g. stable
--tag <string>         Filter by a single tag (case-insensitive); matches if
                        the concept's tags frontmatter contains the value
--format text|json     Output format. Default: text
```

Filters are AND'ed when more than one is given. Concepts are always sorted
by id (ordinal).

#### Text output

Each matching concept is printed on its own line in the same shape the
agent's `ListConcepts` tool uses, followed by a trailing count line:

```
systems/billing-service: Billing Service (status: stable)
2 concept(s).
```

If nothing matches, the command prints `No concepts found.` and exits 0
(no count line).

#### JSON output

`--format json` prints an indented JSON array. Each element is that
concept's full frontmatter dictionary with an `id` key set to the concept
id — including custom fields written by connectors or ingestion (for
example `destination_types`, `source_systems`, nested `generated`).

```bash
compendium list --bundle my-catalog --type "Data Map" --format json | \
  jq '.[] | select(.destination_types | contains("File"))'
```

#### Examples

```bash
# List everything in the sample catalog
compendium list --bundle catalog/sample

# Systems only
compendium list --bundle catalog/sample --type System

# Filter by tag and status
compendium list --bundle catalog/sample --tag billing --status stable

# Machine-readable frontmatter for scripting
compendium list --bundle catalog/sample --format json
```

#### Example output

```
$ compendium list --bundle catalog/sample
integrations/billing-to-inventory: Billing to Inventory: reservation release (status: stable)
processes/order-fulfillment: Order Fulfillment (status: stable)
systems/billing-service: Billing Service (status: stable)
systems/inventory-service: Inventory Service (status: stable)
4 concept(s).
```

---

### `chat`

Start an interactive chat session with the system agent.

```bash
compendium chat --bundle <path> [options]
```

#### Arguments

- `--bundle <path>` — OKF bundle to load. Optional — defaults to the
  repo's `catalog/sample` bundle if omitted.

#### Options

```bash
--allow-write          Enable agent curation tools (CreateConcept, UpdateConceptBody, AddLink, FlagForReview)
```

There's no `--model`, `--temperature`, or `--max-tokens` flag — the model
comes from the config saved by `compendium init` (or the `LITELLM_MODEL`
environment variable, see [Configuration](#configuration) below).

#### Examples

```bash
# Read-only session
compendium chat --bundle my-catalog

# With write permissions
compendium chat --bundle my-catalog --allow-write
```

#### Ending a session

Type `exit` (case-insensitive), or press Enter on an empty line. There are
no in-session slash commands (`/help`, `/clear`, etc.) today — every line
you type that isn't blank or `exit` is sent to the agent as a query.

#### Example Session

```bash
$ compendium chat --bundle my-catalog
Compendium — 4 concept(s) loaded from /home/you/my-catalog
Read-only session — pass --allow-write to let the agent create or modify concepts.
Ask a question, or type 'exit' to quit.

> What does the Billing Service do?
The Billing Service issues invoices, collects payment via the payment
processor, and is the system of record for whether an order has been paid.

Source: systems/billing-service.md (stable)

> exit
```

!!! note "Additional CLI Commands Planned"
    Commands for `read`, `search`, `create`, `update`, `delete`, `validate`, `export`, and `stats` are planned for future releases. Currently, these operations can be performed through:
    
    - **Chat interface** (`compendium chat`) - Use the agent to list, read, search, create, and update concepts
    - **Web UI** (`./bin/web/Compendium.Web`) - Visual interface for all operations
    - **REST API** (`/api/concepts`) - Programmatic access
    - **Direct file editing** - Concepts are plain markdown files

---

## Configuration

### Config Location

There's no config file to edit and no `--config` flag or
`COMPENDIUM_CONFIG` variable. `compendium init` (or the Web UI's Settings
page) persists to `~/.compendium/llm-config.json` plus the OS credential
store for the API key — see
[Configuration](../getting-started/configuration.md#llm-provider-configuration)
for the full breakdown.

### Environment Variables (CI / scripting)

For non-interactive use, `LITELLM_BASE_URL`, `LITELLM_API_KEY`, and
`LITELLM_MODEL` are honored as a fallback when nothing has been configured
via `init` or the Web UI:

```bash
export LITELLM_BASE_URL="https://api.openai.com/v1"
export LITELLM_API_KEY="sk-..."
export LITELLM_MODEL="gpt-4"
```

`LITELLM_MODEL` falls back to `anthropic.claude-sonnet-5` if unset. `chat`
exits with an error telling you to run `init` if neither the persisted
config nor `LITELLM_BASE_URL`/`LITELLM_API_KEY` are set.

## Exit Codes

- **0** — Success
- **1** — Error (missing/invalid arguments, provider not configured,
  source not found, or — for `new` — the target directory already exists
  and isn't empty)

## Working with Concepts

### Listing Concepts

```bash
# Via CLI
compendium list --bundle my-catalog
compendium list --bundle my-catalog --type System --format json

# Via chat
compendium chat --bundle my-catalog
> List all concepts

# Via filesystem
ls my-catalog/systems/
ls my-catalog/integrations/
find my-catalog -name "*.md" -not -path "*/references/*"
```

### Reading Concepts

```bash
# Via chat
compendium chat --bundle my-catalog
> Read the concept systems/order-management

# Via filesystem
cat my-catalog/systems/order-management.md

# Via API (if web server running)
curl http://localhost:5050/api/concepts/systems/order-management
```

### Searching Concepts

```bash
# Via chat
compendium chat --bundle my-catalog
> Search for "payment"

# Via filesystem
grep -r "payment" my-catalog/ --include="*.md" --exclude-dir=references

# Via API
curl "http://localhost:5050/api/concepts/search?q=payment"
```

### Batch Operations

Use shell loops with direct file operations:

```bash
# Count concepts by type
find my-catalog -name "*.md" -not -path "*/references/*" -exec grep -l "^type:" {} \; | \
  xargs grep "^type:" | cut -d: -f3 | sort | uniq -c

# Find draft concepts
grep -l "^status: draft" my-catalog/**/*.md

# Update all drafts to stable (manual verification recommended)
for file in $(grep -l "^status: draft" my-catalog/**/*.md); do
  sed -i 's/^status: draft/status: stable/' "$file"
done
```

### Scripting

Example script to ingest and review:

```bash
#!/bin/bash
BUNDLE="my-catalog"
SOURCE="new-docs/"

# Ingest
echo "Ingesting from $SOURCE..."
compendium ingest --source "$SOURCE" --bundle "$BUNDLE"

# Count new drafts
DRAFTS=$(grep -l "^status: draft" "$BUNDLE"/**/*.md | wc -l)
echo "Created $DRAFTS draft concepts"

# Interactive review (if any drafts)
if [ "$DRAFTS" -gt 0 ]; then
  echo "Starting chat for review..."
  compendium chat --bundle "$BUNDLE" --allow-write
fi
```

## Next Steps

- [Chat Interface Guide](chat.md)
- [Ingestion Guide](ingestion.md)
- [Configuration Reference](../getting-started/configuration.md)
- [OKF Format](../features/okf.md)
