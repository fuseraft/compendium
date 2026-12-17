---
title: Install
description: Install the compendium CLI with the install script, download the Web UI, or build both from source.
---

Compendium has two programs: the `compendium` CLI and the Web UI (`Compendium.Web`). Release
archives are self-contained, so the machine doesn't need .NET.

## The CLI

On Linux or macOS:

```bash
curl -fsSL https://raw.githubusercontent.com/fuseraft/compendium/main/install.sh | bash
```

That installs the latest release to `~/.local/bin/compendium`. Pass `--system` to install to
`/usr/local/bin` instead:

```bash
curl -fsSL https://raw.githubusercontent.com/fuseraft/compendium/main/install.sh | bash -s -- --system
```

On Windows, in PowerShell:

```powershell
irm https://raw.githubusercontent.com/fuseraft/compendium/main/install.ps1 | iex
```

That installs `compendium.exe` to `%LOCALAPPDATA%\compendium\bin` and adds it to your user `PATH`.

Check it worked:

```bash
compendium --version
```

You can also download a CLI archive yourself from
[Releases](https://github.com/fuseraft/compendium/releases): linux-x64, linux-arm64, osx-x64,
osx-arm64 or win-x64.

## The Web UI

Download the `compendium-web` archive for your platform (linux-x64 or win-x64) from
[Releases](https://github.com/fuseraft/compendium/releases), unpack it and run the server:

```bash
mkdir compendium-web && tar -xzf compendium-web-<version>-linux-x64.tar.gz -C compendium-web
cd compendium-web/web && ./Compendium.Web --urls http://localhost:5050
```

On Windows, unzip the archive and run `web\Compendium.Web.exe --urls http://localhost:5050`.
Then open <http://localhost:5050>. See [Web UI](/compendium/guides/web-ui/) for what it does.

## Linux keychain

Compendium keeps your model provider's API key in the OS credential store. On Linux that's the
Secret Service, through `secret-tool`. Install it (`libsecret-tools` on Debian and Ubuntu,
`libsecret` on Fedora) and run Compendium in a desktop session that can unlock the keyring.
Without it, Compendium won't save a key. Use the
[environment variables](/compendium/reference/configuration/#environment-variables) instead.

## From source

You need the [.NET 10 SDK](https://dot.net).

```bash
git clone https://github.com/fuseraft/compendium.git
cd compendium
./build.sh                      # build, test, and publish the CLI to bin/cli/
./bin/cli/compendium --version
```

On Windows, run `.\build.ps1` instead. To run the Web UI from source:

```bash
dotnet run --project src/Compendium.Web
```

It listens on <http://localhost:5050> and opens the sample bundle in `catalog/sample`.
See [CONTRIBUTING.md](https://github.com/fuseraft/compendium/blob/main/CONTRIBUTING.md) for the
other build targets.

## Next

[Quick start](/compendium/start/quickstart/) walks through configuring a model, creating a
bundle, ingesting documents and asking the agent about them.
