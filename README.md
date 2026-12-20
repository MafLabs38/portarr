# Portarr

> Your homelab, at a glance. A self-hosted portal that launches your apps **and** tells you what is wrong — across Docker hosts, VMs, hypervisors and Kubernetes clusters.

Portarr is built in the spirit of the *arr suite (Sonarr, Radarr, Prowlarr…): a single container, an API-first design, pluggable **providers**, and a familiar interface. It does not reinvent your tools — it **orchestrates** them: Docker, Kubernetes, Prometheus, Loki, Grafana, Trivy, your reverse proxy and your identity provider.

> **Status: first MVP.** Launcher and Docker monitoring work; follow the [implementation plan](docs/IMPLEMENTATION_PLAN.md).

## Why

A typical homelab grows to dozens of services on several machines. Knowing whether everything is fine means juggling a launcher, a container UI, an uptime checker, Grafana, an image-update notifier and a vulnerability scanner — none of which knows that *Sonarr belongs to the Media stack, runs on server-1, is deployed from a given IaC repo, has two critical CVEs and an update waiting*.

Portarr connects those dots.

## Features (planned)

- **Launcher** — every app with its real icon, grouped by stack, `Ctrl+K` search, desktop apps included.
- **Health** — HTTP/TCP/ping checks, native container health, heartbeats for jobs, stack viability rules.
- **Infrastructure** — hypervisors → VMs → containers / pods, in one tree; inside *and* outside views of each VM; the operating system of each machine and the graphics card of a Docker host with the containers attached to it.
- **Resources** — "who consumes what" explorer, capacity and over-allocation, disk-full forecasts.
- **Logs** — live tail for containers and pods, history via Loki, probable cause of unexpected stops.
- **Data** — databases, storage and **backup verification** (is the last backup recent, external, plausible?).
- **Maintenance** — image updates, deployed vs declared vs released versions, the platforms the machines run (K3s, operating systems) with their newer versions and end-of-support dates, Dependabot alerts.
- **Security** — image and release CVEs (Trivy), dependency vulnerabilities, login events.
- **MCP servers** — describe your MCP servers once, see which are down, and let any assistant install them on any workstation ([docs/verticals/mcp-servers.md](docs/verticals/mcp-servers.md)).
- **Alerts** — e-mail to the operator, one HTML mail per category (apps, infrastructure, data, maintenance), with its own settings and quiet defaults; off until turned on ([deployment](docs/deployment.md), [notifications](docs/verticals/notifications.md)). In-app and browser push notifications and a periodic digest are planned.
- **As code** — catalog in YAML or container labels, Terraform provider, Helm chart.

See the full [specification](docs/SPEC.md).

## Documentation

| Document | Content |
|---|---|
| [SPEC.md](docs/SPEC.md) | Vision, decisions, domain model, providers, screens, features, roadmap |
| [DESIGN.md](docs/DESIGN.md) | UI guidelines: *arr patterns and Portarr theme |
| [TESTING.md](docs/TESTING.md) | Test strategy: unit, integration, end-to-end |
| [mcp-servers.md](docs/verticals/mcp-servers.md) | MCP servers and workstations: defined in the catalog, replicated onto machines |
| [IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) | Core first, then vertical slices — one PR each |
| [CONTRIBUTING.md](CONTRIBUTING.md) | How to contribute |
| [SECURITY.md](SECURITY.md) | Security policy |

## Tech stack

.NET 10 · ASP.NET Core · SignalR · SQLite / PostgreSQL · React · TypeScript · Vite · TanStack Query · Playwright · Testcontainers · GitHub Actions.

## Development

Requirements: .NET 10 SDK, Node.js 26.13 or newer with Corepack (Yarn 1), Docker for integration and end-to-end tests.

```bash
dotnet run --project src/Portarr.Host        # API on http://localhost:8484
yarn install && yarn start                   # UI on http://localhost:5173 (proxies /api)
```

All commands (tests, lint, e2e) are listed in [CLAUDE.md](CLAUDE.md#commands).

## API

Everything the UI shows is served by a REST API under `/api/v1`, documented by Portarr itself:

| URL | Content |
|---|---|
| `/docs/` | Interactive reference ([Scalar](https://scalar.com)): browse the endpoints, read the models, try a request |
| `/openapi/v1.json` | The [OpenAPI](https://www.openapis.org) document, for generators and tools |

Both are also linked from **System → Status**. The reference is served from the Portarr image (no CDN, no request to a third party) and has its own Content-Security-Policy, the only exception to the strict global one ([D-76](docs/SPEC.md)). In development, `yarn start` proxies `/openapi` and `/docs` to the backend.

## Security notice

Portarr has **local accounts and roles** (D-92 to D-98): every page and API call needs a sign-in, a user has a role (Admin, Operator, Observer, Guest, or your own) and API clients use per-user keys. On a fresh install the first visit asks for a **one-time setup code** printed in Portarr's log (and written to `<data>/setup-code`); set `PORTARR__AUTH__ADMINUSER` and `PORTARR__AUTH__ADMINPASSWORDFILE` to create the administrator at startup instead. Behind a TLS reverse proxy, list it in `PORTARR__TRUSTEDPROXIES` (or set `PORTARR__AUTH__COOKIESECURITY=Always`) so the session cookie is `Secure`. OIDC single sign-on is planned (D-99).

## Configuration

Settings come from `appsettings.json`, overridden by `PORTARR__*` environment variables (`__` separates sections).

| Variable | Default | Purpose |
|---|---|---|
| `PORTARR__URLS` | `http://+:8484` | Listening address |
| `PORTARR__DATAFOLDER` | `/config` in the image, the user's local data folder otherwise | SQLite database and future backups |
| `PORTARR__DATABASE__TYPE` | `Sqlite` | `Sqlite` or `Postgres` |
| `PORTARR__DATABASE__CONNECTIONSTRING` | — | Required for PostgreSQL, e.g. `Host=db;Database=portarr;Username=portarr;Password=…` |
| `PORTARR__CATALOGFILE` | `<data folder>/catalog.yaml` | The [catalog](docs/catalog.md) of environments, stacks, apps, data, knowledge, and the [MCP servers and workstations](docs/verticals/mcp-servers.md); your own icons go in `icons/` next to it. It can be edited from Settings, Catalog (it needs `PORTARR__CATALOG__WRITABLE=true`, a folder Portarr can write and the `catalog.write` permission); download it with `GET /api/v1/catalog/export` (it needs `settings.manage`) and commit it back: git is a backup, not a requirement (D-124) |
| `PORTARR__LOGSOFALLWORKLOADS` | `false` | Serve live logs and usage of containers no app declares |
| `PORTARR__PLATFORMUPDATES` | `true` | Ask `update.k3s.io` and `endoflife.date` about the platforms the machines run (Maintenance → Platforms). `false` for an air-gapped homelab: the versions are shown with no newer version and no support date |
| `PORTARR__IMAGEUPDATES` | `true` | Ask the registries about the images that run (Maintenance). `false` for an air-gapped homelab, where every lookup would only fail |
| `PORTARR__VULNERABILITIES__MINSEVERITY` | `high` | With an [image scanner](docs/connectors/trivy.md) declared (`imageScanner:` in the catalog), the lowest severity (`critical` or `high`; the scanner describes only those two) of the findings shown for the images that run and the latest releases of the repositories, and raised as attention. The counts stay whole |
| `PORTARR__THREATINTEL__ENABLED` | `true` | With an image scanner declared, download once a day CISA's catalog of [known exploited vulnerabilities](docs/connectors/threat-intel.md) and FIRST's EPSS scores, to mark the findings exploited in the wild (a danger, fix or no fix) and rank them by likelihood of exploitation. Both files are read whole: nothing about your fleet is sent. `false` for an air-gapped homelab, or point the two addresses below at a mirror |
| `PORTARR__THREATINTEL__KEVURL` | CISA's `known_exploited_vulnerabilities.json` | The KEV catalog (JSON, CISA's format), https only |
| `PORTARR__THREATINTEL__EPSSURL` | `https://epss.empiricalsecurity.com/epss_scores-current.csv.gz` | The EPSS scores of the day (gzip-compressed CSV, FIRST's format), https only |
| `PORTARR_SCANNER_SECRET` | — | The shared secret of the [image scanner](docs/connectors/trivy.md) (the variable named by `secretEnv:` in the catalog; 32 characters at least, the same value as the scanner's) |
| `PORTARR__AGENT__URL` | — (chat off) | The optional [agent runner](docs/companions.md#agent-runner) (`portarr-agent`) behind the built-in chat, e.g. `http://portarr-agent:8488`. Without it the chat icon is hidden |
| `PORTARR__AGENT__SECRET` | — | Shared with the runner (32 characters at least, `openssl rand -hex 32`); required with `PORTARR__AGENT__URL` |
| `PORTARR__MCP__OAUTH__AUTHORITY` | — (OAuth off) | The issuer of the tokens that open `/mcp` for hosted assistants such as claude.ai, e.g. `https://sso.homelab.example/realms/home` (D-136, [V5](docs/verticals/V5-ai-mcp.md#connecting)); set with the resource |
| `PORTARR__MCP__OAUTH__RESOURCE` | — | The MCP address as the assistant reaches it, e.g. `https://portarr-mcp.homelab.example/mcp`: published as the protected resource and required as the token's audience |
| `PORTARR__MCP__OAUTH__SCOPE` | `portarr-mcp` | The scope the assistant asks for (the one your identity provider maps to that audience) |
| `PORTARR__AUTH__SESSIONDAYS` | `7` | Sliding length of a session |
| `PORTARR__AUTH__COOKIESECURITY` | `Auto` | `Auto` (Secure when the request is HTTPS) or `Always` (Secure, `__Host-` prefix) |
| `PORTARR__AUTH__REQUIRESETUPCODE` | `true` | Ask for the one-time setup code on a fresh install |
| `PORTARR__TRUSTEDPROXIES` | — (none) | Reverse proxies allowed to set `X-Forwarded-For` / `X-Forwarded-Proto`: comma-separated IPs or CIDR networks, e.g. `10.0.0.2,10.0.1.0/24`. Empty: these headers are ignored |

Connectors: [Docker](docs/connectors/docker.md), [Kubernetes](docs/connectors/kubernetes.md), [node_exporter](docs/connectors/node-exporter.md), [NVIDIA GPU exporter](docs/connectors/gpu-exporter.md), [platform versions](docs/connectors/platforms.md), [Proxmox VE](docs/connectors/proxmox.md).

Prometheus: `GET /metrics` needs the `system.view` permission, so a scrape sends a per-user API key (create it in your profile, scope `read`; the user's role must hold `system.view`, as Observer, Operator and Admin do):

```yaml
scrape_configs:
  - job_name: portarr
    metrics_path: /metrics
    authorization:
      type: Bearer
      credentials_file: /etc/prometheus/portarr.key   # holds the ptr_… key
    static_configs:
      - targets: ["portarr:8484"]
```

Probes: `GET /health/live` (the process answers) and `GET /health/ready` (the database answers).

## License

[GPL-3.0](LICENSE), like the *arr apps.
