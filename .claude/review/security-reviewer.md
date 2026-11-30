# Portarr: notes for the security reviewer

What matters in this project (the rules of review-kit decide the levels; the threat model is `docs/THREAT-MODEL.md`):

- **Read-only on the infrastructure** (D-16, D-31): Portarr reads Docker (through a socket proxy), Kubernetes (read-only RBAC), hypervisors and the companions, and never acts on them. The only writes are those listed in rule 6 of `CLAUDE.md` (its own catalog, configuration pushed to a tool, mail to the operator, a scan request to the image scanner). A new write path toward a machine or a companion is the first thing to look for.
- **Secrets**: provider secrets are encrypted at rest, never returned by the API, masked in logs; container environment variables are masked; MCP answers carry no secret (URLs without credentials, no labels, no environment variables). A path where one leaks to a role or a client that should not see it matters.
- **Access**: every page and API call needs a sign-in; each endpoint and MCP tool checks a permission of the role (D-93); an API key never goes beyond its owner's role (D-97); the MCP endpoint and its write tools are off by default (D-86, D-98).
- **Server-side requests** whose target comes from the catalog or from input (connector URLs, registries, the threat-intelligence files, https only): what can be reached, redirects, timeouts and size limits. Untrusted content rendered from Portarr's origin (logs, names, SVG icons) under its strict Content-Security-Policy (the API reference is the only exception, D-76).
- **The built-in chat** (`agent/`, D-87 to D-90): the agent's only tool is Portarr's MCP server and every write is approved by the operator; text it reads from the fleet (names, notes, logs) is data, never instructions.
- No real infrastructure value in this public repository (rule 2 of `CLAUDE.md`).
