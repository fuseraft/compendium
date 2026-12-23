# Security policy

## Reporting a vulnerability

Please don't open a public issue for a security problem. Report it privately on GitHub instead:

**[Report a vulnerability](https://github.com/fuseraft/compendium/security/advisories/new)**

Only the maintainers see the report. Please include:

- what an attacker could do, and what they'd need first (a document they can get ingested, network access to the Web UI);
- the steps to reproduce it, with the version (`compendium --version`, or the git SHA) and whether it's the CLI, the Web UI or the REST API;
- a sample file, if the problem is in ingestion, with anything confidential removed.

We'll work on a fix with you in the private advisory, and credit you when it's published unless you'd rather not be named.

## Supported versions

Fixes go into the latest release. Upgrade to it to get them.

## The trust model

Compendium is a single-user tool. Whoever runs it trusts its own machine and its model provider.

- **Ingested documents aren't trusted.** Concepts come from documents Compendium doesn't control, and a document can carry instructions aimed at the agent. The agent is told to treat concept content as data. Its file tools only read inside the bundle and the directories it has been given (the repository you pick for analysis on the Web UI's Ingest page). They never read `.env` files or private keys. Everything the agent writes is saved as `status: draft`, attributed to the agent, and recorded in the bundle's `log.md`, so a person reviews it before anyone relies on it.
- **Without sign-in, the Web UI and REST API have no accounts.** Anyone who can reach them can read and change the bundles and use the configured model. With `Compendium:Auth:Mode` set to `Saml`, people sign in through the organization's SAML identity provider (Microsoft Entra ID, for instance), get a role per bundle from their groups, and everything they do goes to an audit log. A response must be signed by the identity provider's metadata certificate, answer a request Compendium sent, be addressed to Compendium, and is accepted once. They listen on localhost, and by default they only answer requests addressed to `localhost`, `127.0.0.1` or `[::1]` (`AllowedHosts`), which stops a web page from reaching them through DNS rebinding. Don't expose them to a network you don't trust. If you widen `AllowedHosts` to serve other machines, put an authenticating reverse proxy in front. With `Compendium:AllowFolderAccess` set to `false`, the UI can't open, create or ingest from folders on the server by path.
- **Each bundle is a boundary.** A page, chat or API call works in one bundle at a time. The server refuses bundles whose folders overlap, directly or through a link, and the loader skips files that link out of their bundle.
- **The API key stays in the OS credential store**: Windows Credential Manager, the macOS Keychain, or the Secret Service via `secret-tool` on Linux. Compendium never writes it to a plain file, though for scripting you can pass one in the `LITELLM_API_KEY` environment variable. The rest of the model settings are in `~/.compendium/llm-config.json`.

So an agent reading a file outside the bundle and the directories it was given is a vulnerability, and so is one bundle's content showing up while working in another, reaching anything without signing in when sign-in is on, doing more than your role allows, approving your own draft, a forged, replayed or unsolicited SAML response being accepted, the model API key reaching a browser, and so is an ingested document that gets a write saved as anything but `draft`, or replaces a concept a person reviewed. Someone on the same machine using the Web UI is expected.
