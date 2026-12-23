---
title: Sign-in and roles
description: Sign people in with Microsoft Entra ID (including GCC High) or another SAML identity provider, and decide what each group may do in each bundle.
---

With sign-in on, the [Web UI](/compendium/guides/web-ui/) and the [REST API](/compendium/reference/api/)
serve only people who signed in through your organization's SAML 2.0 identity provider. What each person
may do is set per bundle, by the groups they belong to. Everything they do is written to an
[audit log](#the-audit-log).

## Roles

Roles in a bundle include the ones above them in this table:

| Role | Can |
|------|-----|
| **Reader** | Browse, search, read and chat with the agent. |
| **Contributor** | Also add documents, and create, edit, link and flag drafts. |
| **Reviewer** | Also approve or reject drafts, but never one they wrote. |
| **Curator** | Also delete reviewed concepts. |

Two roles apply to the whole server and give no access to any bundle's content:

| Role | Can |
|------|-----|
| **Administrator** | Change the server's settings, such as the model provider. |
| **Auditor** | Read the audit log. |

A bundle you have no role in doesn't appear anywhere: not in the bundle list, search, the agent, or the
API, which answers as if it doesn't exist.

## Configure it

Sign-in needs every bundle listed under `Compendium:Bundles`, and folder access off, so nobody signed in
can open folders on the server. List each role's groups by Entra object ID (or by app role value):

```json
{
  "Compendium": {
    "AllowFolderAccess": false,
    "Auth": {
      "Mode": "Saml",
      "Saml": {
        "IdpMetadata": "https://login.microsoftonline.us/<tenant-id>/federationmetadata/2007-06/federationmetadata.xml?appid=<app-id>",
        "EntityId": "https://compendium.example.gov",
        "PublicUrl": "https://compendium.example.gov"
      },
      "Administrators": ["<group-object-id>"],
      "Auditors": ["<group-object-id>"],
      "SessionHours": 8
    },
    "Bundles": [
      {
        "Id": "hr-cui", "Name": "HR", "Path": "/srv/catalogs/hr", "Marking": "CUI",
        "Readers": ["<group-object-id>"],
        "Contributors": ["<group-object-id>"],
        "Reviewers": ["<group-object-id>"]
      }
    ]
  }
}
```

| Key | Meaning |
|-----|---------|
| `Auth:Mode` | `None` (the default) or `Saml`. |
| `Auth:Saml:IdpMetadata` | The identity provider's federation metadata: a URL or a file. Compendium re-reads it twice a day, so a signing certificate rollover is picked up. |
| `Auth:Saml:EntityId` | Compendium's identifier at the identity provider (Entra's **Identifier (Entity ID)**). |
| `Auth:Saml:PublicUrl` | The address people use. The reply URL is this plus `/saml/acs`. Set it when Compendium is behind a reverse proxy. |
| `Auth:Saml:NameClaims` | Claims to take the user name from, first match wins. Defaults to Entra's `name` claim (the UPN), then the SAML NameID. |
| `Auth:Saml:MembershipClaims` | Claims that carry groups or roles. Defaults to Entra's `groups` and `role` claims. |
| `Auth:Administrators`, `Auth:Auditors` | Groups that hold the server-wide roles. |
| `Auth:SessionHours` | How long a sign-in lasts, up to 24. Defaults to 8. It doesn't extend while you use it. |
| `Bundles:N:Readers`, `Contributors`, `Reviewers`, `Curators` | Groups that hold each role in that bundle. |
| `Bundles:N:ReleaseAuthorities` | Groups that approve sanitized copies of that bundle's content for a bundle with a lower `Level`. Reading the bundle is enough; see [Releasing to a lower level](/compendium/guides/web-ui/#releasing-to-a-lower-level). |

The server won't start with roles set but sign-in off, with folder access on, or with the bundle given
only as `Compendium:BundlePath`, so nobody believes a bundle is protected when it isn't.

## Set up Microsoft Entra ID

These steps are the same in Azure Government (GCC High), where the portal is
<https://portal.azure.us> and sign-in happens at `login.microsoftonline.us`.

1. In **Enterprise applications**, create a new application (**Create your own application**,
   "Integrate any other application you don't find in the gallery").
2. Under **Single sign-on**, choose **SAML** and set:
   - **Identifier (Entity ID)**: your `EntityId`, such as `https://compendium.example.gov`.
   - **Reply URL (Assertion Consumer Service URL)**: `https://compendium.example.gov/saml/acs`.
   - **Sign on URL**: `https://compendium.example.gov/`.

   You can also upload Compendium's metadata from `https://compendium.example.gov/saml/metadata`.
3. Under **Attributes & Claims**, add a group claim: **Groups assigned to the application**, source
   attribute **Group ID**. Sending only the application's groups keeps every account under the limit of
   150 groups a SAML token can carry; past it, Entra sends a link instead of the groups, and Compendium
   refuses the sign-in and says why.
4. Under **Users and groups**, assign the groups you'll name in the configuration. (Assigning groups to an
   application needs Microsoft Entra ID P1 or higher.)
5. Copy the **App Federation Metadata Url** from **SAML Certificates** into `IdpMetadata`.

Sign in once with an account from each group and check what it can do.

## How a sign-in is checked

- Compendium starts every sign-in, and only accepts an answer to a request it sent: an answer the
  identity provider sends unprompted is refused. The request travels in a protected `RelayState`, so any
  server instance can check the answer.
- The response must be signed by a certificate in the identity provider's metadata, be addressed to your
  `EntityId`, come from the metadata's issuer, and still be in its validity window.
- Each response is accepted once.
- The session keeps only the groups your configuration names, so the cookie stays small and carries
  nothing else about the account.
- **Sign out** ends the Compendium session. You may still be signed in to your organization's account in
  that browser, so signing in again may not ask for a password.

## The audit log

With sign-in on, every sign-in, page view, search, chat question, write, review decision, settings change
and refused request is written to an audit log, with who, when, which bundle and from what address.
Searches and questions are recorded as asked, so treat the log as being as sensitive as the content.

It's a JSON Lines file per UTC day, `audit-YYYY-MM-DD.jsonl`, in `audit/` next to the server, or in
`Compendium:Audit:Path`. Point your log forwarder (a Splunk universal forwarder, for instance) at that
folder. Auditors can also read a day's entries on the **Audit Log** page; reading it is recorded too.

```json
{"at":"2026-12-23T14:02:11Z","actor":"jdoe@agency.gov","action":"search","outcome":"ok","bundle":"hr-cui","detail":"pay periods","ip":"10.1.4.20"}
```

Behind a reverse proxy, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` so the address is the
person's rather than the proxy's.

## Running more than one instance

Sessions and sign-in requests are protected with ASP.NET Core data protection keys. Every instance needs
the same keys: share the key folder, or configure a shared key store. The check that a response is used
only once is per instance.

## What isn't built yet

- The REST API takes the signed-in browser session; there are no API tokens for scripts yet.
- Group membership is read when you sign in. A change in Entra takes effect at the next sign-in.
