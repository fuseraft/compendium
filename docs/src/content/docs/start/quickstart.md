---
title: Quick start
description: Configure a model, create a bundle, ingest some documents, ask the agent about them, and review what it wrote.
---

This takes you from nothing to a bundle you can ask questions about. You need the `compendium`
CLI ([Install](/compendium/start/install/)) and an OpenAI-compatible model provider: a LiteLLM
proxy, OpenAI, or a local Ollama.

## 1. Configure your model

```bash
compendium init
```

It asks for three things:

- **Provider base URL**, e.g. `https://litellm.example.com` or `http://localhost:11434/v1` for Ollama.
- **API key**, which goes in your OS keychain.
- **Model**. Compendium lists the provider's models when it can, so you can pick one by number.

The Web UI reads the same settings, so you only do this once.
See [Configuration](/compendium/reference/configuration/).

## 2. Create a bundle

```bash
compendium new my-catalog
```

That makes a directory with an `index.md`, an empty `log.md`, a `references/` folder for source
files, a bundle spec in `.compendium/config.json` declaring the `System`, `Process` and
`Integration` types, and one example concept. Put it in git:

```bash
cd my-catalog && git init && git add . && git commit -m "New bundle" && cd ..
```

See [Bundles and concepts](/compendium/guides/bundles/) for what each file is.

## 3. Ingest some documents

```bash
compendium ingest --source ~/Documents/architecture --bundle my-catalog
```

Compendium reads every file it supports under the source folder (PDF, Word, Excel, CSV, email,
draw.io, Visio, ArchiMate and more), writes one concept per document, row, message or diagram
element into `my-catalog/documents/`, and copies each original into `my-catalog/references/`.
Files it can't read are listed, and don't stop the run.

Use `--type` to file the concepts under another type, such as `--type System`. See
[Ingestion](/compendium/guides/ingestion/).

## 4. Ask the agent

```bash
compendium chat --bundle my-catalog
```

```text
> Which systems does the billing service talk to?
```

The agent searches and reads concepts with its tools, answers from them, and cites the concept
ids it used. Everything ingested is a `draft`, and the agent says so when it answers from one.
Type `exit` to quit.

To let the agent create and edit concepts, pass `--allow-write`. Whatever it writes is a
`draft` too. See [Chat](/compendium/guides/chat/).

## 5. Review in the Web UI

Start the [Web UI](/compendium/guides/web-ui/), open **Load Bundle**, and enter the path to
`my-catalog`. **Review** lists every draft. Read each one, then **Approve** it to mark it
`stable`, or **Reject & Delete** it. See [Review](/compendium/guides/review/).

Commit the bundle again, and the diff shows exactly what changed.
