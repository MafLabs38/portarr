# 0028 — OAuth on the MCP endpoint for hosted assistants

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-01
- **Spec**: D-136; first part of D-99

## Context

The maintainer wants to use Portarr from claude.ai, Claude Desktop and the Claude mobile app, not only from Claude Code: dictate an idea on the phone and have the assistant know the fleet. These clients add a remote MCP server as a *custom connector*, and they connect from their vendor's cloud with OAuth only: there is no field for an API key. The MCP authorization specification makes the server an OAuth protected resource (RFC 9728): the 401 names a metadata document, the document names the authorization server, the client obtains a token there (authorization code with PKCE) and presents it as a bearer. The homelab already runs an identity provider that signs its owner in (D-99 planned OIDC for the pages).

## Decision

1. **Portarr is a protected resource, never an authorization server.** It publishes the metadata at `/.well-known/oauth-protected-resource` (bare and followed by the resource's path), announces it with `scope` in the 401 of `/mcp`, and validates the tokens of one configured issuer: signature by the issuer's published keys, issuer, audience equal to the configured resource, lifetime. It issues no token, registers no client and stores no secret of the provider: the identity provider does all of that, configured by the operator.
2. **A token acts as an account, with that account's whole role, like a `full` API key** (not a `read` one: the maintainer wants the assistant to hold exactly the rights of the account, writes included, 2026-12-01). Its subject is linked to a `Users` row through the `ExternalIssuer`/`ExternalSubject` columns D-99 prepared; the role is read at every request; each tool keeps checking its own permission. The link is set by an administrator (Settings, Users), one identity for one account. It keeps the issuer it was made with: if the authority changes, the old links open nothing and are shown as no link until they are made again.
3. **One endpoint only.** A token opens `/mcp` and nothing else; elsewhere a bearer is a key. On `/mcp`, a bearer with the three parts of a JWT goes to the token handler, anything else (a `ptr_` key, a chat token, an environment key, `X-Api-Key`) to the key handler: the keys keep working unchanged.
4. **A valid token with no linked account is a 403**, with one line in the activity per subject and ten minutes that gives the subject to link. A 401 would send the client back to the sign-in in a loop.
5. **Off by default**, on with the issuer and the resource; startup fails on half a configuration or on a non-https address (http is allowed on loopback for development).
6. **The Microsoft JWT bearer handler** (`Microsoft.AspNetCore.Authentication.JwtBearer`, first-party, the version of ASP.NET Core) validates the tokens; the metadata and the challenge are a few lines of Portarr's, read at request time so that every configuration source counts.

## Alternatives considered

- **Portarr as its own authorization server** (dynamic client registration, consent page, token issuance): the hardest part of OAuth to get right, a second sign-in next to the identity provider, and secrets to keep. The homelab has an identity provider; Portarr checks its tokens.
- **Dynamic client registration or client ID metadata documents at the identity provider**: a matter of the provider's configuration, not of Portarr's; anonymous registration lets anyone create clients in the realm, and the client metadata documents are experimental in Keycloak. The pre-registered client works everywhere.
- **Mapping the subject automatically** (by e-mail or user name claim): would let whoever controls that claim at the provider become any Portarr user of that name; an explicit link by an administrator does not.
- **The MCP SDK's authentication handler** (`AddMcp`): it serves the metadata as soon as it is registered, while OAuth here is off by default and read at request time, and by default derives the metadata address from the request's host, which a reverse proxy rewrites. The metadata and the challenge are a few lines; writing them keeps the resource's configured address and keeps everything off when OAuth is off.
- **A token for the whole API**: not needed by the assistants, and a wider door; it comes with the OIDC sign-in of the pages (D-99, later).

## Consequences

- An operator who wants a hosted assistant configures a client and a scope at the provider, two variables in Portarr, and lets the assistant's network reach `/mcp`, the metadata and the provider.
- Revoking access: remove the link, disable the user, or end the session at the provider (the access token lives a few minutes).
- The OIDC sign-in of the pages (D-99) will reuse the same link between an identity and an account.
