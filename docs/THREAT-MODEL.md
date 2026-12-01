# Threat model

> Read by the review agents of review-kit (their rules: `rules/review-rules.md`): a finding is blocking only when an attacker named here can reach an asset named here, past the barriers listed here. One page; the maintainer decides what is in it. *(Draft of 2026-11-30, to be confirmed by the maintainer.)*

## What is protected

1. **The infrastructure Portarr reads**: its access to Docker (the socket is root on the host), Kubernetes, hypervisors and companions must never become a way to change them. Portarr informs, the operator acts (D-16, D-31).
2. **The secrets Portarr holds or sees**: the credentials of the connectors and companions (tokens, kubeconfig, mail, the shared secrets of the scanner and the agent runner), the environment variables of the containers, the users' passwords, sessions and API keys.
3. **The map of the homelab** (internal addresses, host names, topology, logs): shown only to a role allowed to see it.
4. **The catalog**: the description the operator, the screens and the assistants rely on; changed only by a role that may write it, and never broken by a write.
5. **The host that runs Portarr**: not taken over through what Portarr reads or serves.

## Who may attack, and how

- **Someone on the network who is not signed in**: Portarr may be exposed through a reverse proxy.
- **A signed-in user with a narrow role** (Guest, Observer, a custom role), or an API key: trying to see a secret, a page or a tool beyond the role, or to write.
- **An assistant connected over MCP, or the built-in chat's agent**, steered by prompt injection: trying to go beyond its key's role, to write without approval, or to send a secret out. A hosted assistant (claude.ai, through OAuth, D-136) reaches `/mcp` from its vendor's cloud, with the whole role of the account it is linked to, writes included: that is the maintainer's choice (2026-12-01), not a defect.
- **The content of what Portarr reads and shows**: container and pod names, labels and logs, registry and release metadata, SBOMs, public feeds, text in the catalog. It may try script injection in the UI, injection into a URL, a path or a query, or to steer an assistant.

## Out of scope

- An attacker who already holds the host, the Docker socket proxy, a cluster administrator credential, the identity provider or the maintainer's accounts.
- An administrator acting within their role: they configure every connector and its address.
- The hardening of the companions and of the reverse proxy themselves; what they return is still data, shown as such.
- The test and end-to-end stacks and their fake values, the development sandbox and the maintainer's own machine.

## Barriers that already hold

- Every page and API call needs a sign-in; each endpoint and MCP tool checks a permission of the role, on the server (D-92, D-93); an API key never goes beyond its owner's role (D-97); an OAuth access token (D-136) opens `/mcp` only, must come from the configured issuer for this resource (audience), and acts only as the enabled account an administrator explicitly linked to its subject (an unlinked or disabled one gets a 403); a fresh install asks for a one-time setup code.
- Read-only by construction: a Docker socket proxy with only the endpoints Portarr needs, a read-only Kubernetes role, connectors that only read (the bounded writes are listed in rule 6 of `CLAUDE.md`).
- Secrets encrypted at rest, never returned by the API, masked in logs; MCP answers without secrets; the MCP endpoint and its write tools off by default (D-86, D-98), and OAuth on it off unless an issuer and a resource are configured (D-136), with a rate limit (D-70).
- Catalog writes need `catalog.write` and a writable catalog; they are versioned, validated whole, written atomically and audited (D-83 to D-86, D-134).
- A strict Content-Security-Policy and security headers (the API reference is the only exception, D-76).
- The chat's agent has Portarr's MCP server as its only tool (no shell, files or web), and every write is approved by the operator (D-87 to D-90).
- The review agents of CI have read-only tools and no shell, and the diff they read is prepared by a step with no model (the action of `MafLabs38/review-kit` that `.github/workflows/ai-review.yml` pins); fork pull requests get no secret.
