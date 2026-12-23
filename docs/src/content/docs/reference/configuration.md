---
title: Configuration
description: Where Compendium keeps its model settings and API key, the environment variables it reads, and the Web UI's settings.
---

## The model

Compendium talks to any provider with an OpenAI-compatible API: a LiteLLM proxy, OpenAI, Azure
OpenAI behind a proxy, or a local Ollama (`http://localhost:11434/v1`). It needs a base URL, an
API key and a model id.

Set them with `compendium init` or on the Web UI's **Settings** page. Either one configures both.
**Settings** can also fetch the provider's model list for you to pick from.

| Setting | Where it's kept |
|---------|-----------------|
| Base URL and model | `~/.compendium/llm-config.json` (`%USERPROFILE%\.compendium\` on Windows) |
| API key | The OS credential store, under service `compendium`, account `llm-api-key` |

The credential store is Windows Credential Manager (target `compendium/llm-api-key`), the macOS
Keychain, or on Linux the Secret Service through `secret-tool`. Compendium never writes the key to
a file. On Linux without `secret-tool` it refuses to save one, so use the environment variables
below.

```json title="~/.compendium/llm-config.json"
{
  "baseUrl": "https://litellm.example.com",
  "modelName": "anthropic.claude-sonnet-5"
}
```

## Environment variables

The CLI falls back to these when `~/.compendium/llm-config.json` or the stored key is missing,
which suits CI and scripts:

| Variable | Meaning |
|----------|---------|
| `LITELLM_BASE_URL` | The provider's base URL. |
| `LITELLM_API_KEY` | The API key. |
| `LITELLM_MODEL` | The model id. Default `anthropic.claude-sonnet-5`. |

`compendium chat` also reads them from a `.env` file at the root of a source checkout, or next
to the `compendium` executable. `.env.example` in the repository lists them.

## Web UI settings

The Web UI reads ASP.NET Core configuration: `appsettings.json` next to the server, environment
variables (`:` becomes `__`), or command-line options (`--Key value`).

| Key | Default | Meaning |
|-----|---------|---------|
| `Compendium:Bundles` | none | The bundles the server serves, each with `Id`, `Path`, and optionally `Name`, `Marking` and `Level` (higher for more restricted; see [Releasing to a lower level](/compendium/guides/web-ui/#releasing-to-a-lower-level)). See [Several bundles](/compendium/guides/web-ui/#several-bundles). |
| `Compendium:BundlePath` | `catalog/sample` | The one bundle served when `Compendium:Bundles` is empty, relative to the working directory. Ignored if it doesn't exist. |
| `Compendium:Auth:Mode` | `None` | `Saml` turns on sign-in. See [Sign-in and roles](/compendium/guides/sign-in/#configure-it) for the `Compendium:Auth:*` keys and each bundle's role lists. |
| `Compendium:DataPath` | `data` | The folder for what the server keeps about people rather than bundles, such as [bookmarks](/compendium/guides/web-ui/#bookmarks). Keep it on storage cleared for the most restricted bundle the server serves, since it holds those bundles' concept ids. |
| `Compendium:Recognition:Enabled` | `false` | Show [recognition](/compendium/guides/web-ui/#profiles) on profiles, for work others rely on. |
| `Compendium:Usage:Enabled` | `true` | Count how each bundle's concepts are used, for [Reports](/compendium/guides/web-ui/#usage-and-content-health). Counts only, never who. |
| `Compendium:Usage:KeepSearchText` | `false` | Also keep the text of searches that found nothing, so curators see what people couldn't find. |
| `Compendium:Audit:Path` | `audit` when sign-in is on, otherwise off | The folder for the daily audit log files. Setting it turns the log on without sign-in too. |
| `Compendium:AllowFolderAccess` | `true` | Whether the UI may open, create and ingest from folders on the server by path. Turn it off on a shared server. See [Folder access](/compendium/guides/web-ui/#folder-access). |
| `AllowedHosts` | `localhost;127.0.0.1;[::1]` | The host names the server answers to. See [Security](/compendium/security/). |
| `Urls` | `http://localhost:5000` | Where it listens. `--urls http://localhost:5050` sets it. |
| `LLM:BaseUrl`, `LLM:ApiKey`, `LLM:ModelName` | a local Ollama with `llama3.2` | Used only when **Settings** and `compendium init` have saved nothing. |

## The bundle spec

Each bundle can carry its own `.compendium/config.json`, declaring its concept types. See
[The bundle spec](/compendium/guides/bundles/#the-bundle-spec).
