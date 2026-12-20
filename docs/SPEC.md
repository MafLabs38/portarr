# Portarr — Functional and Technical Specification

> **Status**: draft v0.3, requirements gathering well advanced.
> **Related documents**: [DESIGN.md](DESIGN.md) (UI guidelines) · [TESTING.md](TESTING.md) (testing strategy) · [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md) (plan by verticals)
> **Last updated**: 2026-12-20
> **Audience**: the project owner, contributors, and mockup tools (this file is self-contained enough to produce mockups from).
>
> ⚠️ This document is intended for the **public repo**. It contains **no real infrastructure values**. All names (`server-1`, `homelab.example`, "Media" stack…) are examples.

## Legend

| Marker | Meaning |
|---|---|
| ✅ | **Frozen**: decided, does not change without a new ADR |
| 🟡 | **Proposed**: drafted by the analyst, pending validation |
| ❓ | **Open**: unanswered question, see §14 |
| ♻️ | **Superseded**: replaced by a later decision, named in the row |

Identifiers: `D-xx` decision · `F-XXX-nn` feature · `NF-nn` non-functional requirement · `Q-xx` question.

---

## Table of contents

1. [Vision](#1-vision)
2. [Frozen decisions](#2-frozen-decisions)
3. [Users and use cases](#3-users-and-use-cases)
4. [Domain model](#4-domain-model)
5. [Status model](#5-status-model)
6. [Architecture](#6-architecture)
7. [Providers and capabilities](#7-providers-and-capabilities)
8. [Navigation and screens](#8-navigation-and-screens)
9. [Feature catalog](#9-feature-catalog)
10. [Non-functional requirements](#10-non-functional-requirements)
11. [Security](#11-security)
12. [Engineering and delivery](#12-engineering-and-delivery)
13. [Roadmap](#13-roadmap)
14. [Question register](#14-question-register)
15. [Glossary](#15-glossary)
16. [Changelog](#16-changelog)

---

## 1. Vision

### 1.1 Pitch

**Portarr** is a self-hosted portal for homelabs and small infrastructures. It brings together in a single application:

- a **launcher**: all your web applications, organized by theme, one click away;
- an **operations console**: health, live logs, metrics, updates, security vulnerabilities, logins.

It works the same way wherever your services run: Docker host, VM, hypervisor or Kubernetes cluster.

It is designed in the spirit of the *arr suite (Sonarr, Radarr, Prowlarr…): a standalone, API-driven application, extensible through **providers**, that **builds on existing tools** instead of rewriting them.

### 1.2 Problem

A typical homelab accumulates dozens of services across several machines. To answer "is everything OK?", you currently have to juggle:
- a launcher (Heimdall, Homepage);
- a container tool (Portainer, Dozzle);
- an uptime tool (Uptime Kuma);
- a metrics tool (Grafana);
- an update tool (Diun, What's Up Docker);
- a security scanner (Trivy).

None of these tools knows that *Sonarr is part of the Media stack, runs on server-1, is deployed by a given IaC repo, has 2 critical vulnerabilities and a pending update*.

### 1.2.1 Field observations (gathered 2026-10-26)

The original need comes from real-life situations:

- **We are flying blind.** Many small applications have been deployed over time. We don't know when they go down or when they need maintenance, and we have to hop from tool to tool to understand what is going on.
- **The hypervisor UI only sees the outside.** It shows disks, the array and VM state well, but nothing of what runs **inside** the VMs. The reverse is also true: from inside a VM, you cannot see the pressure the hypervisor is under.
- **Silent failures.** A real example: VMs were shutting down "at random". The probable cause was hypervisor RAM exhaustion (several VMs with 12 GB each), which killed a VM to reclaim memory. Nothing reported it.
- **Data is a blind spot.** The number of databases keeps growing, with no way of knowing whether there is enough space left to store them, or whether backups (to S3) are actually performed and valid.
- **No alerting.** Information only arrives if you go looking for it. We want to be notified (email, push notification) when something is wrong.
- **Too many URLs.** Between the applications and their admin consoles (e.g. the identity provider's console), it is hard to remember which link to open.

### 1.3 Value proposition

1. **A unified model** (§4) that links applications, stacks, workloads, environments and IaC sources.
2. **A single view** of health, with navigation familiar to *arr users.
3. **The conductor rather than the Swiss Army knife**: Portarr aggregates and links; it delegates the storage of metrics, logs and scans to specialized tools.
4. **A DevOps approach**: configuration as code, deployment via IaC, API first.

### 1.4 Out of scope

| Portarr **is not** | It delegates to |
|---|---|
| A metrics database (TSDB) | Prometheus, VictoriaMetrics… |
| A log store | Loki, or the Docker/Kubernetes APIs for real time |
| An advanced dashboarding tool | Grafana (Portarr deep-links to it) |
| A continuous deployment tool | Terraform, Ansible, ArgoCD, Flux… (Portarr can *trigger* and *display*) |
| A vulnerability scanner | Trivy, Grype |
| An identity provider | Keycloak, Authentik, Authelia… |
| A full replacement for Portainer or the Kubernetes dashboard | Portarr covers day-to-day operations, not fine-grained administration |

---

## 2. Frozen decisions

| # | Decision | Rationale |
|---|---|---|
| ✅ D-01 | **Name: Portarr.** Public repo `maflabs38/portarr`. | A nod to the *arr suite (*portal* + *arr*). Existing namesakes: small projects with no direct relation (see §14, Q-40). |
| ✅ D-02 | ***arr spirit**: standalone application in **a single container**, REST API first (the UI consumes it), extensible through providers, **navigation inspired by the *arr apps**. | Proven, familiar model that is simple to deploy. |
| ✅ D-03 | **Conductor**: integrates existing tools, does not reimplement them, stores neither metrics nor logs. | The value lies in the model and the links. |
| ✅ D-04 | **.NET (C#) backend**, ASP.NET Core, latest LTS (.NET 10). | .NET showcase, same foundation as Sonarr and Radarr. |
| ✅ D-05 | **React frontend** (TypeScript, Vite). | Like the *arr apps. |
| ✅ D-06 | **SQLite by default, PostgreSQL as an option.** | Zero dependencies to get started. |
| ✅ D-07 | **Public, generic and configurable project.** The product (public repo) is strictly separated from any personal configuration (private repo). | Portfolio and reusability. |
| ✅ D-08 | **Reference: Sonarr and Radarr.** We adopt their patterns in modern .NET, without their NzbDrone legacy. | Proven best practices and learning. |
| ✅ D-09 | **The spec is organized by feature** (§9): each feature describes the need, the display and the data sources **for each environment type**. | Miss no feature, and be able to build mockups from the spec. |
| ✅ D-10 | **Priority: observability first, launcher second.** The main value is to *see* the state of the whole fleet and to be *notified*. The launcher is a convenience: essential, but secondary. | Observations §1.2.1: the real problem is flying blind. |
| ✅ D-11 | **Connect the outside and the inside.** A VM (or a node) is seen both from its host (allocation, state, hypervisor memory pressure) and from the inside (guest OS, workloads), and the two views are correlated. | This is precisely what the hypervisor UI does not do. |
| ✅ D-12 | **Data is in scope**: databases, storage space and backups are first-class objects, not a detail. | Current blind spot (§1.2.1). |
| ✅ D-13 | **Three first-class execution families**: **VMs** (via their hypervisor and from the inside), **Kubernetes** (multi-node clusters, including remote nodes connected through a tunnel) and standalone **Docker**. None of them is a late add-on. | Real mixed fleet, migrating from VMs to a k3s cluster with an off-site worker node. |
| ✅ D-14 | **Maintenance includes the code**: an app can be linked to its source code repository. Portarr then surfaces its dependency alerts (e.g. Dependabot), its published releases and the end of life of its frameworks and runtimes. | "Knowing when to maintain" = knowing when a dependency or runtime becomes dangerous (§9.6, §9.7). |
| ✅ D-15 | **Every application in the fleet is tracked, not just the ones you launch**: web apps (openable in one click), thick clients / desktop applications, headless services. The launcher shows **frontends**; backends (databases, internal APIs) remain workloads. | A thick client also has dependencies, vulnerabilities and versions to track. |
| ✅ D-16 | **Portarr informs, the operator acts.** *Amended by D-122: this is about the infrastructure; the catalog, Portarr's own configuration, is written through the UI, the API and the MCP. Amended by D-129: Portarr also writes to the operator, by mail.* In v1, no automatic remediation: no Portarr-driven GitOps, no PR creation, no automatic updates. A problem translates into a clear signal (⚠ "vulnerability detected" badge, issue, notification), and the operator decides and acts with their own tools. | The scope is already vast: the first goal is an accurate picture. Automation is a possible evolution, not a v1 goal. |
| ✅ D-17 | **One reference tool per capability, chosen among the most widely used.** For each need, we pick **one** proven, popular tool (maintained container, solid API), integrate it properly, then broaden. No exotic tools, no "just in case" connectors. See §7.0. | Start minimal: one tool that works well beats ten half-finished connectors. |
| ✅ D-18 | **Per-feature method: what to watch → with which tool → how Portarr connects to it.** Each feature documents these three steps before being implemented. | The main work of the project is integration, feature by feature. |
| ✅ D-19 | **Two fundamental concepts: the Application and the Stack.** An **application** is most often materialized by a container, sometimes by a bare-metal service (or by nothing at all, for a thick client). A **stack** is a constellation of applications that form a whole. Both can be created **in two equivalent ways**: from the **UI** (novice user) or through **configuration** (YAML manifest, labels, Terraform). | Core of the product, confirmed by interview #4. |
| ✅ D-20 | **The reverse proxy is a special component.** It is the one that assigns subdomains: Portarr reads its routes to automatically link an application to its URL, know whether it is protected by SSO and detect broken routes (F-NET). | Source of truth for URLs in a homelab. |
| ✅ D-21 | **The spec is validated against a real fleet.** The inventory of a real infrastructure (kept in the private repo) serves as a set of concrete cases; every generic finding is carried over into the spec. | Pragmatism: start from what exists. |
| ✅ D-22 | **Reference observability: the Grafana stack.** Prometheus for metrics, Loki for logs, Grafana for exploration, with collection based on the **OpenTelemetry** standard (Grafana Alloy). ELK / OpenSearch is ruled out as the v1 reference and may come later as an additional provider. | Much lighter (Loki only indexes labels, versus Elasticsearch's full-text indexing and JVM), the Kubernetes standard for metrics, already in place. The OpenTelemetry collector avoids lock-in. |
| ✅ D-23 | **Full, mandatory test pyramid**: unit, integration (real services via Testcontainers) and end-to-end (Playwright), with blocking thresholds in CI. Details: [TESTING.md](TESTING.md). | Professional quality, portfolio showcase, fearless refactoring. |
| ✅ D-24 | **Implementation as a core then verticals**, one vertical = one PR with its definition of "done" (three levels of tests, compliant UI, demo mode, docs, dogfooding). Details: [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md). | Modular, provider-based application: each integration ships and is validated on its own. |
| ✅ D-25 | **Formalized design guidelines**: mandatory *arr patterns for structure, Portarr theme through tokens only. Details: [DESIGN.md](DESIGN.md). | Strict adherence to the *arr pattern, including by AI agents. |
| ✅ D-26 | **English everywhere in the repository**: code, comments, documentation, commits, issues and PRs are written in English. The UI ships in English with a French translation (i18n). | Public, international project; maximize the potential audience and contributors. |
| ✅ D-27 | **License: GPL-3.0**, like the *arr apps. Code adapted from Sonarr/Radarr is allowed, with attribution. | Consistency with the *arr ecosystem and freedom to reuse its proven components. |
| ✅ D-28 | **Data access: Dapper + FluentMigrator** (like Sonarr), no EF Core. Explicit SQL, migrations replayed on SQLite and PostgreSQL. | Data is not central to Portarr (configuration, inventory, issue history); explicit SQL keeps queries visible and lightweight; stays in the *arr philosophy. |
| ✅ D-29 | **Backend tests: xUnit v3 + NSubstitute + AwesomeAssertions** (all free licenses). Replaces the NUnit + Moq of the first draft. | Most common choice in modern .NET, consistent with the organization's .NET template. |
| ✅ D-30 | **Portarr collects and reports, it does not compute.** Thresholds, aggregations, alert evaluation and any calculation live in the connected tools (Prometheus, Alertmanager, Kubernetes, backup tools…). Portarr's own logic is limited to **orchestration**: linking entities, combining the states reported by the tools, presenting them. Reinforces D-03. The retired reader (D-100, D-102, D-117) returned raw readings only. **Amended by D-59, D-72 and D-74:** three bounded exceptions for host metrics, all arithmetic on readings the catalog links to one machine and labelled as such: a rate between two reads of one counter (the CPU load over the delta of `node_cpu_seconds_total`), the split of one total into its parts (memory used, reclaimable, free), and the composition of a machine from its linked parts (containers, guests, the host agent: sums and differences, as on a hypervisor). Showing the sum of what the catalog links together (a cluster's nodes, a stack's workloads, a count of alerts) is orchestration, not computing. **Amended by D-127:** a display threshold on a disk's fill (orange from 90 %, red from 95 %) and a ZFS pool's size composed from its datasets. Still out: thresholds, alert evaluation and statistics (averages, percentiles, trends). **Amended by D-119:** a fourth bounded exception: the warning before an end of life (within 90 days of the support date a source gave), the same kind of exception as the certificate warning of D-52. | A clean application is a relay that relies heavily on the tools, not a second monitoring engine. |
| ✅ D-31 | **Portarr never acts on the infrastructure.** *Amended by D-122: the catalog is not the infrastructure. Amended by D-129: a mail to the one configured recipient, through the notification package, is a message to the operator, not an action on the infrastructure. Amended by D-131: asking the image scanner companion to scan an image Portarr names is a request for a report, not an action on the infrastructure: the scanner only pulls image layers from registries.* No imperative action (start, stop, restart, scale, IaC job triggering). The only write allowed: **declarative configuration pushed to a tool through its API or its configuration files**, when a connector declares it (e.g. a backup schedule, a scrape target). Rules only raise alerts, never automatic actions. Reinforces D-16. | Portarr is a reporter; acting stays with the operator and their tools. |
| ✅ D-32 | **Standalone first.** With no connector at all, Portarr works as a launcher and an inventory (apps, links, stacks, which environment they run on), like a Heimdall-type portal. Each connector plugged in adds capabilities (metrics, logs, health, updates…); missing data is shown as "not connected", never as an error. | Low entry barrier; the ecosystem is opt-in, connector by connector. |
| ✅ D-33 | **Resources expressed in vCPU (cores) and RAM consumed**, the same way across every environment type (Docker host, VM, hypervisor container, Kubernetes pod and node). The percentage of the parent's capacity is secondary; Kubernetes adds request and limit. | Uniform units make a container on the hypervisor, a VM and a pod comparable. |
| ✅ D-34 | **Portarr runs on the hypervisor host**, next to the reverse proxy, as the place with the most height; it understands VMs and their workloads through connectors. | The central view belongs at the top of the hierarchy. |
| ✅ D-35 | **One class library per connector** (`Portarr.Providers.Docker`, `Portarr.Providers.Prometheus`…), compiled into the application. Loading external DLLs may come later at little cost, since connectors are already isolated. No plugin marketplace or third-party contributor model is designed for now. | Solo project; maximum decoupling is the goal, a plugin ecosystem is not. |
| ✅ D-36 | **Configuring tools is allowed, tool logic is not.** A connector may push configuration to its tool through the tool's API or configuration files (alert rules, scrape targets, a backup policy…): this is the preferred way to get the right information. What is forbidden is re-implementing in Portarr business logic tightly coupled to a tool (own threshold evaluation, own query engine). Any tool-specific code stays inside its connector library; the Core knows only capabilities. Refines D-30 and D-31. | Portarr steers the tools, it does not replace them. |
| ✅ D-37 | **Alerts are evaluated by the tools** (Prometheus/Alertmanager, Kubernetes, backup tools…) and received by Portarr, which links them to apps, stacks and environments. Rules can be edited from Portarr only when the connector can push them to the tool (D-36). Portarr's own signals are limited to orchestration: combining reported states (a stack degraded because a critical member is down). | No second alerting engine; one source of truth per rule. |
| ✅ D-38 | **The collector kit is not part of Portarr.** The product documents, per connector, what must be installed and how to connect it; deploying the tools is each operator's own IaC (for this project: the private config repo). The only compose files in the repo are test fixtures (E2E stack) and a minimal example. **Amended by D-117:** the product ships no machine-side component; installing the tools it reads stays the operator's. | An installation kit would mirror one particular infrastructure; Portarr stays generic. |
| ✅ D-39 | **Forge: GitHub only** for v1, organization repositories included (private ones through a read-only token). Version and vulnerability information comes from Dependabot and the GitHub APIs. | Single forge actually used; the forge connector stays behind a capability so another one can be added later. |
| ✅ D-40 | **The hypervisor is a first-class environment**: its own resources, its VMs and its containers are shown like any other environment. v1 reference: Unraid (dogfooding); the Proxmox node and its LXC containers followed (D-128). If the hypervisor goes down, Portarr goes down with it: accepted, the outage is obvious anyway (no external heartbeat required). | It is the top of the hierarchy and where Portarr runs (D-34). |
| ✅ D-41 | *Amended by D-131: not a Trivy server but a scanner companion that runs the Trivy command line.* **Vulnerabilities of running images are in scope**, not only those of the operator's own code: a critical CVE in a third-party image (identity provider, media server…) must be visible so the operator updates it. Portarr reads a **scanner companion** (the Trivy command line, not a Trivy server) through a connector; severities below a configurable threshold (HIGH by default) are hidden. | Knowing about a critical flaw in what actually runs is a core reason for the tool. |
| ✅ D-42 | **No fixed access topology.** Several reverse proxies may coexist and chain (a proxy on the hypervisor forwarding to a VM, then to a cluster ingress). Portarr supports several route connectors at once and resolves a chain of routes down to the workload. First route connector: SWAG/nginx (dogfooding); Traefik / Kubernetes Ingress next. | Real homelabs mix containers, VMs and clusters in many layouts; the model must not assume one. |
| ✅ D-43 | **Backups: observe and report only** for now. Portarr shows which databases and volumes exist, whether they have a backup, and the last successful one (date, size, destination); it creates or configures nothing. The reference tool is chosen when V11 starts. | The first need is visibility: today nobody knows whether the backup scripts actually run. |
| ✅ D-44 | **The catalog file is the primary source** of environments, stacks and apps: it is written and maintained as code (by hand, by IaC or by an AI agent). The UI shows it read-only, with its origin; Settings shows the configuration rather than editing it (*amended by D-122: Settings, Catalog edits it when writes are on*). Creating apps from the UI stays a later option for operators who want it (F-CAT-04). | Automation first: one versioned file is easier to generate, review and rebuild than state edited in a UI. |
| ✅ D-45 | **Tiles show the container state and the healthcheck separately**, like Portainer: "Up 3 h" / "Exited (1)" on one line, "healthy" / "unhealthy" / "starting" / "no healthcheck" on the other; the app's overall status is the tile's frame color. | The two signals answer different questions (is it running? does it work?) and must both be visible at a glance. |
| ✅ D-46 | **Public and LAN URLs, picked automatically.** An app may have public (DNS) and LAN URLs; a URL whose host is a private IP is a LAN URL. When no LAN URL is declared, Portarr derives one from the environment's `address` and the container's published port. The launcher opens LAN URLs when Portarr itself is opened on a LAN address, public ones otherwise, with a Public/Local switch to force either. Resolves Q-07. | One-click access from home and from the Internet, without writing every URL twice. |
| ✅ D-47 | **Icons resolve in this order**: the operator's own icon library (an `icons/` folder next to the catalog, versioned with it), then the dashboard-icons community set by name, then a name guessed from the container image, then the app's initial. Portarr serves every icon from its own API and caches community icons in its data folder: browsers never call a third-party CDN, and icons keep working offline. | Custom apps get their real logo; common apps need no configuration; no tracking, offline homelabs supported. |
| ✅ D-48 | **An app can be made of several workloads** (micro-services, database), each `critical` (default) or `optional` for the app; the tile summarizes them ("7/8 up"). A stack groups the apps that form one solution, including back-end services used by a single product. | A product built as micro-services is one thing for its operator, while each service keeps its own status. |
| ✅ D-49 | **One spec page per vertical** (`docs/verticals/`), written before or with the vertical: need, scope, behavior, acceptance criteria, decisions. SPEC.md stays the global reference and links to them. | The spec evolves with the product, vertical by vertical, close to the code that implements it. |
| ✅ D-50 | **HTTP checks on by default, with opt-out.** Every web app with a URL is checked (GET on its public URL, else its LAN URL, every 60 s, 10 s timeout, 2xx/3xx up, redirects not followed). `check:` in the catalog overrides it per app (URL, expected statuses, keyword, interval, timeout, critical) and `check: false` turns it off. A check is critical by default: failing, it turns the app Down even when its container is Up; `critical: false` only degrades it. | "Up" does not mean the app answers; most containers have no healthcheck, so the useful signal must not depend on configuration. |
| ✅ D-51 | **Check history in memory only**: the last 90 results per check; a restart starts a new history. Uptime over 24 h / 7 d / 30 d comes later, from a tool or a persistent store. | Enough to see flapping and recent incidents without making Portarr a metrics store (D-03). |
| ✅ D-52 | **TLS certificate expiry read during the HTTP check**, from the handshake, validation kept on: less than 14 days before expiry the app is Degraded, expired or invalid it is Down. | Expired certificates are a classic homelab outage; the data comes for free with the check. |
| ✅ D-53 | **Cloudflare as an environment** (`runtime: cloudflare`): its Pages projects and Workers are workloads (state from the latest production deployment). The API token is read from an environment variable named in the catalog, never written in it; read-only permissions only (Pages Read, Workers Scripts Read). | Apps hosted on a CDN are part of the fleet; the catalog stays versionable without secrets. |
| ✅ D-54 | **Infrastructure is a live dashboard, not a list.** One compact card per machine (a Docker host, a Kubernetes node), side by side: CPU line chart over the last 10 minutes, load bar, memory ring, and the top running consumers as bars (scaled to the heaviest, share of the machine as text), each opening its workload page. Each connector is read as fast as its data changes (Docker every 3 s; Kubernetes every 5 s, a point only when metrics-server measured again, ~15–20 s) and the page refreshes every 2 s with the age of the last sample; values are kept **in memory only** (10-minute ring buffer per machine, lost on restart). It replaces the Workloads list and the Checks page; statuses stay on the Apps page. | D-03 holds: a short live window is not metrics storage. Long history and trends are Prometheus' job (V8). The operator asked "how is my machine running and what consumes it", not for another table. |
| ✅ D-55 | **Kubernetes connector over plain HTTPS**, no SDK: four read-only endpoints (`/api/v1/nodes`, `/api/v1/pods`, metrics.k8s.io nodes and pods). Token of a read-only ServiceAccount from an environment variable named in the catalog, cluster CA from a file next to the catalog (the only trusted root, host name checked). Pods are workloads (namespace, node, readiness), nodes are machines. Usage and logs are separate connector capabilities: pods serve usage, not logs yet. | Small dependency surface and the same idioms as the Docker and Cloudflare connectors; minimal RBAC (D-31, rule 9). Amended by D-103 (https only unless `allowInsecure`). |
| ✅ D-56 | **Kubernetes selectors survive rollouts**: an app matches pods by `namespace` and `app` label (or name prefix, or exact name); when several pods match, the running and ready one is shown. **Amended by D-106:** any labels, not only `app`. | Pod names change on every rollout; a catalog must not be edited for each deployment. |
| ✅ D-57 | **A Docker host's usage is the sum of its containers**, labelled as such: Docker cannot see the host. Capacity comes from `/info` (or the containers' stats when a socket proxy refuses it). A host metrics seam (`IHostMetricsSource`) lets a node_exporter or Prometheus reader replace it (node_exporter is the source since D-72). **Amended by D-72:** a machine that declares a node_exporter shows that host's own values; the container sum stays the fallback for a machine that declares none. | Honest numbers without installing anything on the hosts; the upgrade path is an integration, not a collector (D-38). |
| ✅ D-58 | **Charts with Chart.js** (`react-chartjs-2`), colors read from the design tokens at render time, values always written next to the chart; the page opts out of Dark Reader-style recoloring (`darkreader-lock`). | The stack chosen in DESIGN.md §1.1; canvas charts cannot read CSS variables, and recoloring extensions hid bars and rings. |
| ✅ D-59 | **A machine can be a VM on another environment of the catalog**: `host: <environment id>` on an environment, `kubernetes.nodeHosts: { <node>: <environment id> }` per node. The host must be a single machine (a Docker or launcher-only environment). A hypervisor's card then shows its VMs as they report themselves: memory split into Containers, VMs (the memory each guest reports, i.e. its allocation) and Free; CPU as Containers plus the VMs' guest-reported load, labelled as such and as a lower bound when a guest only sees its containers. Guests say "VM on <host>". Nothing is installed on the hypervisor. **Amended by D-72 and D-74:** a hypervisor that declares host metrics shows its own CPU and memory, and the memory ring is split as D-74 says. **Amends D-30:** the composition of a hypervisor from the guests the catalog places on it. | A hypervisor's Docker engine sees neither its VMs nor its own processes: "62 GB free" on a host whose memory is mostly allocated to VMs was wrong. D-11 asks to correlate the outside and the inside; the catalog already knows both sides, and a host agent (node_exporter, D-57) can replace the estimate later. |
| ♻️ D-60 | **Data assets are discovered from storage, not declared.** *Superseded by D-77: the maintainer rejected discovery as too generic.* A Docker container with a bind mount or named volume that runs a known engine (recognized by image, else by data path), belongs to a catalog app, or is named by a backup job; every PersistentVolumeClaim mounted by a pod (its engine and apps from the running pods that mount it). Ids `docker@<env>/<container>`, `kubernetes@<env>/<namespace>/<claim>`. System mounts (socket, `/proc`, `/etc`, a single file) are not data. Recognition names the engine; Portarr connects to no database. | The maintainer does not know which databases exist; a list that must be written by hand would miss exactly the forgotten ones. |
| ♻️ D-61 | **Known backup jobs in the catalog until a tool reports them.** *Superseded by D-78 (targets and sources of followed data) and D-80/D-81 (tool connectors).* `backups:` entries (what runs, `covers` by app or asset id, `target` local or s3, `every`, `storedOn`, last run written by hand, optional `source`). A job is Late after 1.5 × `every` without success, Failed when its last attempt failed after its last success. An asset takes the best state of its jobs, Not covered without any. 3-2-1 view: local copy, off-site copy, every copy on the physical machine of the data (through VMs and nodes, D-59). | Visibility first (D-43): the jobs that exist today are scripts, a plugin and CronJobs, none with an API; the register is the bridge until a backup tool is chosen (Q-50). |
| ✅ D-62 | **`IBackupSource` is the backup seam**: `ListJobsAsync` returns every job a tool defines on an environment (reference, name, schedule, repositories, last run, snapshots). The `BackupMonitor` reads, every minute and in memory only, the tools the declared data names; a tool that cannot be read marks its copies Unknown with a reason code. Sources: `backrest` (D-80), `k8up` and `cronjob` (D-81). | Backrest and K8up plug in without changing the Core; a refused connector must not hide what the operator knows. **Durations** (16-7): the catalog has one duration grammar (`30s`, `5m`, `24h`, `7d`; a bare number is seconds), parsed once (`CatalogValues.ParseDuration`) with the bounds of each key: `maxAge: 90s`, `check.interval: 1d` and a host agent's `interval: 2m` all read the same way. **Sources** (16-1): the closed list of backup tools in `BackupSourceKinds` and their typed properties in the catalog are an accepted cost of D-62 for now: adding a tool adds its kind and its document in Core, on purpose, because each tool's reference is shaped differently (a plan id, `namespace/name`, an item); a generic `{ tool, environment, ref }` is the day a third tool of the same shape asks for it. **Time zone of a schedule** (16-6): a job carries the IANA zone its cron is read in (a CronJob's `spec.timeZone`, else UTC; K8up: UTC); the next run is computed in that zone, a skipped daylight-saving hour runs just after the gap, and a tool that does not say (Backrest reads its cron in its host's local time) or a zone the host does not know shows the cron text only, no guessed time. |
| ✅ D-63 | **A Data page, after Infrastructure** *(reworked by D-82)*: coverage and 3-2-1 summary, assets grouped by environment with the unprotected first, then the backup jobs. Proposal for the backup tool in [verticals/V3-data-backups.md](verticals/V3-data-backups.md#tool-proposal-q-50--proposal-awaiting-the-maintainers-choice) (restic: Backrest for hosts and VMs, K8up for the cluster), awaiting the maintainer's choice. | "If everything crashes, can I get my state back?" needs one answer per piece of data, not a list of jobs. |
| ✅ D-77 | **Data is declared, not discovered.** The catalog's `data:` section lists the data the operator follows, each linked to an app: `id`, `name`, `kind` (postgresql, mariadb, influxdb, vault, sqlite-app-config, volume, files, cluster-state…), `where` (environment, namespace, workload, claim, path: informative), `importance` and `targets`. Only declared assets appear on the Data page. The discovery code (Docker mounts, claims, engine recognition) and the `backups:` section are removed. | The maintainer: "Data must be managed by the user like Apps and Infrastructure: a declared source, not a scan of every possible database. I don't want to follow everything; some apps matter more than others." A scan listed every scratch volume and could not say what matters. |
| ✅ D-78 | **Importance is the accepted loss window; targets name the copies and the tools that prove them.** `critical` 24 h, `important` 7 days, `comfort` 30 days, overridable per asset with `maxAge`; a copy is late once its newest success is older than the window plus one hour of grace. `targets` are `local` (the array) and `offsite` (B2 or S3); a target left out is not wanted, a target without source is Missing. A target's sources, any of which proving a copy: `backrest: { plan }`, `k8up: { schedule, item? }`, `cronjob: <ns>/<name>`, `manual` (true or a date). | Importance is a decision about loss, not about the app's health; one number per level keeps the policy readable, and the tools (not Portarr) decide how often to back up (D-30, D-43). |
| ✅ D-79 | **Seven states per copy, the worst per asset** *(amended 2026-10-31: "Unknown" mixed three situations)*. Protected (success within the window); **Waiting for first run** (the job exists in the tool and has not run yet, with its next run when its schedule is a cron expression, read in UTC); Unknown (the tool cannot be read: unreachable, refused, unexpected answer); **Not set up** (the tool is declared but not configured on that environment: no connector, missing credentials, token or cluster CA, a configuration the operator must fix); Late; Failed (the last attempt failed after the last success, even inside the window); Missing (declared and no job found, or the item absent from the snapshots). Severity grows in that order. With several sources the best counts; an asset takes the worst of its copies. **At risk** is late + failed + missing: Waiting, Unknown and Not set up are *not proven*, not *lost*, and have their own counters. Summary: followed, protected, at risk, waiting, not set up, unknown, and "x of y critical assets have an off-site copy" (a copy that succeeded at least once) with **z pending**: a critical asset whose off-site job has not run yet is still not protected, so it is not in x, but it is shown as pending (blue) rather than as a gap (red), and the MCP overview reports it as an `info` finding (`critical-offsite-pending`) instead of the `critical-without-offsite` warning. | An unreachable tool is not a failed backup: saying Failed there would be a lie, saying Protected a worse one. A job that has not had its first run yet is not at risk, and a tool nobody set up is not "unknown": it is a task for the operator, in its own color. Off-site coverage of what is critical is the figure that answers "can I get my state back?". |
| ✅ D-80 | **Backrest connector (`backrest`).** Per environment, `backrest: { url, userEnv, passwordEnv }` (the variable names, never the credentials). Portarr POSTs `GetConfig` and `GetOperations` per plan (Connect protocol, JSON; Backrest v1.14.1) and calls no mutating method; a plan is a job (schedule, one repository), its operations give the last backup, last success, snapshot and bytes (success and warning are snapshots, error a failure). Backrest has no read-only account: restrict the network, and the connector keeps plan and repository ids only, never the passwords `GetConfig` carries. | Backrest is the chosen tool for hosts and VMs (Q-50). Its API is the only way to read the real result of each run. Backrest has no read-only role, so **its login is an administrator's**: with `userEnv`/`passwordEnv` the URL must be https, or `allowInsecure: true` accepts http on a trusted network; the URL is normalized to end with `/` so a path prefix is kept. |
| ✅ D-81 | **K8up and CronJob connectors (`k8up`, `cronjob`).** Through the existing Kubernetes connector: `k8up.io/v1` `Schedule` (cron, backend kind), `Backup` (owned by a Schedule, `Completed` condition) and `Snapshot` (date, paths, repository; optional), operator v2.16 / chart 4.10; and `batch/v1` `CronJob` with its `Job`s. `item` narrows a Schedule to the snapshots whose path holds it. The read-only ServiceAccount needs `get, list` on those resources (group `k8up.io`, `batch`); until granted they answer `http-403`. | K8up is the chosen tool for the cluster; existing CronJobs keep the local copy meanwhile. **Namespace by namespace** (16-4): the sources read only the namespaces the catalog's references name (`IBackupSource.ListJobsAsync` takes the references), so a namespaced Role is enough; a list longer than 20 pages of 500 is an error, not a silently truncated answer. |
| ✅ D-82 | **The Data page is the policy against the facts.** Sources read (tool, environment, age of the reading, or why not), summary figures that filter the list (`?filter=at-risk`, `late`, `failed`, `missing`, `waiting`, `not-set-up`, `unknown`, `protected`, `offsite-gap`), then critical / important / comfort sections grouped by app, at-risk first; each row shows the local and the off-site copy side by side with their state, last success and the job behind them. The "same machine" 3-2-1 analysis is dropped: off-site is a target of its own. | Same pattern as Maintenance (D-75); the maintainer reads one page to know what to fix first. |
| ✅ D-83 | **The API edits the catalog file, at the text level** (refines D-44). The file stays the source of truth; one Core editor (`ICatalogEditor`) serves the API and the MCP write tools. An edit names an item of a top-level list (`environments`, `stacks`, `apps`, `data`, `links`, `providers`, plus `mcpServers` and `workstations`, D-125) and carries the version the caller read (16 hex digits of the text's SHA-256): a different version is refused (409), writes are serialized. The whole resulting file goes through the catalog parser (400 with field paths, file untouched), is written to a temporary file in the same folder, flushed and renamed over the catalog (rewritten in place when a single-file bind mount refuses the rename), after copying the previous version to `catalog.yaml.bak-<timestamp>` (the last `PORTARR__CATALOG__BACKUPS`, 10 by default); the catalog is reloaded at once and the watcher's later event finds the same version, so the own write is never reported. **Comments are kept by splicing text**: YamlDotNet's representation model drops comments but keeps each node's start; the editor diffs the old item with the new one and rewrites only what changed (a value in place, a new key or list item after the last one in the file's indentation and the majority style of the list, flow `- { … }` or block, a removed key or item with its lines); a flow item is one line and is rewritten whole, in block style only when it gains multi-line text, and a comment that followed it moves to its own line. Limits: comments inside a rewritten node are lost, comment lines above a removed item stay. Every result is read back and compared with the intended document; on a mismatch the whole item is rewritten, and if that fails too nothing is written. No database; splitting the file later stays possible (the editor addresses items, not the file). | The maintainer wants to describe or change the environment by asking an assistant instead of editing complicated YAML, without losing the file as code (D-44) nor the comments that explain it. |
| ✅ D-84 | **The catalog carries descriptive knowledge** for people and AI assistants: `notes` (Markdown, at most 8000 characters) on environments, machines, stacks, apps, links and providers; `access` on an environment or a machine (`ssh: { alias, host, port, user, key, jump }` with the key file's name only, `consoles: [{ label, href }]`, `notes`); `machines: [{ name, notes, access }]` under an environment (cluster nodes, VPS); `links: [{ id, from, to, kind, name, network, notes }]` between environments or machines (`wireguard-tunnel`, `vpn`, `lan`, `peering`, `ssh-tunnel`, `other`; ends checked, `environment/machine` when a name is ambiguous); `providers: [{ id, name, kind, console, account, usedBy, notes }]` (cdn, paas, dns, registrar, cloud, vps, storage, backup, email, git, registry, monitoring, other; `usedBy` checked against apps and environments). **Never secrets**: a heuristic refuses private keys and certificates, SSH key material, well-known token formats, `password=…` assignments, credentials in URLs and long random strings, naming the field, never the value. Portarr never uses this knowledge to connect anywhere (D-31). It is rendered in the knowledge base (D-69) and by the read tool `get_environment_knowledge`. | Assistants must understand the environment (which machines are tunnelled together, how to reach them, which providers are involved) to help; the catalog is where the operator already describes it. |
| ✅ D-85 | **Catalog writes are off by default and need `catalog.write`** (amended by V7, D-97: they were keyed by `PORTARR__APIKEY` until accounts). `PORTARR__CATALOG__WRITABLE=true` turns them on and requires a caller whose role holds `catalog.write` (a signed-in user, a per-user key of such a user, or the deprecated `PORTARR__APIKEY`, 32 characters at least, which acts as the `system` principal). Off: 403; not signed in or a wrong key: 401; a role without the permission: 403. 30 writes per minute per client, counted before the key is checked. **Every write is audited in an append-only JSON Lines file next to the catalog** (`catalog.audit.jsonl`, rotated once past 1 MiB): time, channel (`api`, `mcp`), client address, user name (`system` for the environment keys, D-96), operation, item, versions before and after, which keys changed (never values, never keys); `GET /api/v1/catalog/audit` lists the latest. A file rather than the database: the history belongs with the file it describes, survives a change of database and is readable with any tool; the accounts' own audit (D-96) is in the database. | Writing the operator's source of truth is a deliberate choice; until accounts exist, a key and a trace are the minimum. |
| ✅ D-86 | **MCP write tools, enabled separately** (amends D-68): with `PORTARR__MCP__WRITETOOLS=true` the server adds `get_catalog_item` (read the item and the version first), `upsert_app`, `remove_app`, `upsert_stack`, `upsert_environment`, `upsert_machine`, `upsert_data_asset`, `add_link`, `upsert_provider`, `remove_catalog_item` and `set_notes`, and since D-122 and D-125 `upsert_mcp_server`, `upsert_workstation` and `get_catalog_item_check`, annotated not read-only (destructive when they replace or remove; `get_catalog_item_check`, the dry run, is annotated read-only and writes nothing), and instructions to read first, change only what was asked and never write a secret. They go through the same editor as the API (D-83, same validation, versions and audit, channel `mcp`) and need the catalog to be writable. Off, they are not even listed. They edit Portarr's description of the fleet, never the infrastructure (D-31). The Assistant page shows whether they are on and the latest audited edits. **Edits to how a host is reached** *(17-1, amended by D-123: they used to be refused, then waited for approval; amended by D-134: written at once by a role holding `settings.manage`, refused to any other)*: `runtime`, every connector section of an environment (`docker`, `kubernetes`, `cloudflare`, `backrest`, `hostMetrics`, `nvidiaGpu`, `proxmox`…) and an app's `check` carry an address and the name of the variable that holds its credential, so whoever could write them could make Portarr send that credential elsewhere. An MCP edit that sets or changes one is written at once when the key's role holds `settings.manage` and refused otherwise (D-134), one that leaves them out keeps them, and what `get_catalog_item` returns leaves them out; the tool `get_catalog_item_check` checks an item without writing it (D-122). If the catalog's folder is not writable, the catalog is reported read-only. | The assistant in the IDE, and the future built-in chat, describe the fleet for the operator; read tools stay unchanged. |
| ✅ D-87 | **The built-in chat runs an agent CLI headless, behind an adapter, in an optional container** (`portarr-agent`, [ADR 0008](adr/0008-headless-agent-cli-behind-an-adapter.md)). Claude Code first: `claude -p` with stream-json in and out, one process per active conversation (new: `--session-id`, later: `--resume`), at most `PORTARR_AGENT_MAX_SESSIONS` (3) at once, stopped after `PORTARR_AGENT_IDLE_MINUTES` (15) idle, interrupted then killed on cancel. An adapter per CLI maps its protocol to the runner's events (text deltas and blocks, thinking, tool calls and results, permission requests, turn end with usage, errors); conversations are JSON files in the runner's data folder, replayed on the event stream. Node.js 22, TypeScript run without a build, no runtime dependency. Authenticated by a shared secret (bearer, compared by hash in constant time); Claude credentials from `CLAUDE_CODE_OAUTH_TOKEN` or `ANTHROPIC_API_KEY`, never logged. No PTY, no screen scraping. | Structured events give exact tool calls and permissions; the CLI stays swappable; Portarr's image stays free of agent CLIs and model credentials. |
| ✅ D-88 | **The chat's only tool is Portarr's MCP server; every write waits for the operator.** The CLI runs with `--strict-mcp-config` (Portarr's `/mcp` only, the key in a per-process file of mode 600), `--tools ""` plus the built-ins disallowed, `--setting-sources ""`, its own config directory and an empty working directory (no settings, hooks or `CLAUDE.md`), its own short system prompt, Portarr's read tools pre-allowed and `--permission-prompt-tool stdio` for the rest; never `--dangerously-skip-permissions`. The runner decides: `mcp__portarr__get_*`, `list_*`, `find_*` run; any other Portarr tool becomes an "Apply this change?" card (tool and arguments) answered by Approve (the input sent unchanged) or Reject (denied, the agent told not to retry); anything else is denied without asking; cancel or a stopped process refuses pending writes. The CLI's environment is an allow-list (never the runner's secret nor the MCP key). | The operator wanted a chat that describes and edits Portarr's configuration with confirmation, without a shell or access to the machines (D-31). |
| ✅ D-89 | **Portarr proxies the chat, off by default.** `PORTARR__AGENT__URL` and `PORTARR__AGENT__SECRET` (32+ characters; startup fails on a malformed URL or a weak secret); without the URL `/api/v1/assistant/chat` says `enabled: false` and its other endpoints are 404. Endpoints: state and agents, conversations (list, create, read, delete), messages, events (SSE, counted with the log streams), permission answers, cancel. Ids and names are checked before forwarding, nothing of the browser's request is forwarded, the runner's 401 or silence is a 502. Writes go through the MCP write tools and so the catalog editor (D-83, D-86); the runner sends `X-Portarr-Origin: chat:<conversation>`, kept in the audit as `via` (informative). Per user since V7 (D-98): `chat.use`, own conversations, approving needs `catalog.write`, a per-turn token instead of the shared MCP key. | One place for credentials and access, the browser never talks to the runner; the audit tells chat edits apart. The proxy to the runner lives in `Portarr.Mcp` (`ChatController`, `ChatService`, `AgentRunnerClient`) with the assistant it serves, an exception recorded in ADR 0006; it is the runner's only client, and the typed `ChatStatusResource` is Portarr's contract with the panel, whatever the runner adds. |
| ✅ D-90 | **The chat panel follows an IDE chat.** A header icon (shown only when the chat is on) opens a side panel on the right, resizable (320 to 960 px, pointer or arrow keys, kept per browser), full screen under 768 px: conversations (latest first, delete, "waiting for your approval"), new chat, the messages (`role="log"`; Markdown through the safe built-in renderer; thinking and tool calls collapsed with their state, arguments and shortened result; permission cards with Approve and Reject; a usage line per turn; the answer shown live while written), and a prompt that takes typing and pasting on several lines (Enter sends, Shift+Enter breaks the line), agent and model selectors, Stop while a turn runs. | The maintainer dictates by pasting and wants the IDE experience inside Portarr. |
| ✅ D-91 | **The portal has an identity: a name, a logo and the version, in the sidebar.** A top-level `portal: { name, logo, colors: { name, version } }` section of the catalog (all optional; defaults: "Portarr", Portarr's own porthole and the accent token, the yellow of its logo, for both texts). A color is `#rgb`, `#rrggbb` or one of the theme tokens `accent`, `accentDeep`, `secondary`, `ink`, `inkSoft`, `inkMuted`, validated strictly by the parser, the API and the MCP tool (no other CSS can get through; the UI re-checks it before putting it in a style). `name` is one line of at most 40 characters; `logo` is a path **relative to the catalog folder** (`branding/logo.png`): forward slashes, no `..`, no absolute or drive path, no hidden segment, png, webp or svg, at most 1 MiB, checked by its content (signature of a png or webp; an svg must be well-formed without script, event handler, `foreignObject` or DTD), and never followed through a link out of the folder. `GET /api/v1/portal` returns the name, the resolved `colors`, the logo URL (`/api/v1/portal/logo?v=<hash of the file>`: immutable cache once the hash is in the URL) and the running version (open, like the rest of the UI's data); `GET /api/v1/portal/logo` serves the file with an ETag, `nosniff` and the icons' policy (`default-src 'none'; sandbox`, D-47); a declared logo that fails the checks falls back to Portarr's own and `logoProblem` says why. Writes are catalog writes (D-83, D-85): `PUT /api/v1/portal` (`name` and/or `colors`; `version` optional since the identity is all it changes), `PUT /api/v1/portal/logo` (multipart upload, checked and written atomically to `branding/` next to the catalog, a previous file of that name kept as `.bak-<timestamp>`, audited as `upload-logo`, then `portal.logo` set through the editor) and `DELETE /api/v1/portal/logo`: catalog writable, API key, rate limit, 1 MiB. The editor edits the `portal` mapping like an item (section `portal`, id `portal`), at the text level, comments kept. MCP: `get_portal` (read; name, logo, version to send, the logos already in `branding/`) and `set_portal` (write, so it waits for the operator's approval in the chat) change the name and the two colors and choose a logo among the files already in `branding/`; an image is uploaded by the operator in the UI. UI: a badge at the bottom of the menu, with no card or border around it (name and `v<version>` in the configured colors, the image alone clipped to rounded corners, the logo with the name as alt text, version refreshed with the system status query). The sidebar is a full-height column pinned under a pinned header: its menu scrolls on its own and the badge stays at the bottom of the visible window while the page content scrolls; under 768 px the menu is a bar ending with the logo only. An Identity card under **Settings > General** (name, colors, logo; needs `catalog.write`; read-only with a hint when writes are off), not under System > Status, which stays read-only facts like Sonarr's. The identity lives in the fleet catalog rather than in configuration because it is part of what the operator describes there (the name of the infrastructure shown beside its stacks and environments), is versioned and audited with it, and travels with the catalog file; this **amends D-83**: the editor's model has one singleton section, `portal`, beside the lists of items with an id. |
| ✅ D-92 | **Local accounts with a cookie session; login required** (step 1 of C2, pulled forward as V7, [ADR 0009](adr/0009-local-accounts-and-permission-based-roles.md)). A `Users` table (SQLite and PostgreSQL migrations): user name (unique, case-insensitive), display name, password hash (`PasswordHasher<T>`, PBKDF2, from `Microsoft.Extensions.Identity.Core`, not full Identity), role, avatar file, created, last sign-in, disabled, failed attempts, lockout end, a security stamp, and nullable `ExternalIssuer`/`ExternalSubject` for OIDC (D-99). Forms login, *arr style: `POST /api/v1/auth/login` sets the `portarr_session` cookie (HttpOnly, `SameSite=Strict`, Secure whenever the request is HTTPS, sliding expiry `PORTARR__AUTH__SESSIONDAYS`, 7 by default; a browser-session cookie unless "keep me signed in"). The cookie names the account only: the role and the permissions are read at every request, so an edit applies at once; a password change or a disable ends the sessions (security stamp). **Sign-in failures are one generic answer** (unknown user, wrong password, disabled and locked look the same, and each costs one hash check); 5 failures lock the account for 5 minutes (`PORTARR__AUTH__MAXFAILEDATTEMPTS`, `LOCKOUTMINUTES`); 10 sign-in attempts per minute per client address (429); failures are logged and audited without the password. **First run** (F-SET-07, partial): while no user exists every page shows a setup screen; `POST /api/v1/auth/setup` creates the first Admin through one `INSERT … WHERE NOT EXISTS` inside a transaction (the table locked on PostgreSQL), so racing requests cannot both win, and answers 409 forever after. Optional unattended first run: `PORTARR__AUTH__ADMINUSER` with `PORTARR__AUTH__ADMINPASSWORDFILE` (a file, never an environment variable), read once at startup while the table is empty. Passwords are 10 to 128 characters. **The first run is guarded by a one-time setup code**: on a fresh install with no unattended first run, Portarr prints a code in its log and writes it to `<data>/setup-code` (owner-only); the setup screen asks for it, and it is gone once the first administrator exists (`PORTARR__AUTH__REQUIRESETUPCODE=false` removes the guard; an install that already has users is unaffected). There is **no "none / trusted network" mode** (Sonarr's *External* and *Disabled for local addresses*): it would turn a published port or a misconfigured proxy into an open Portarr; single sign-on is the job of OIDC and its trusted-header mode (D-99), which still map a request to a Portarr user. `/metrics` needs `system.view` (a Prometheus scrape sends a read-scoped per-user key; see the README). | The portal is about to show real infrastructure to people other than its operator; everything later (roles, scoped keys, per-user chat) checks against an identity. Constant-cost generic failures and an atomic first run close the usual account-takeover paths of a self-hosted app. |
| ✅ D-93 | **Roles are named sets of permissions.** The permissions are a closed list defined in code, one authorization policy each: `apps.view`, `infrastructure.view`, `data.view`, `maintenance.view`, `assistant.view` (the Assistant page: Portarr's own MCP server, knowledge base), `chat.use`, `mcp.use` (the MCP page: the operator's MCP servers and workstations, D-115), `catalog.write` (includes approving chat writes), `system.view`, `settings.manage`, `users.manage`, and the reserved `secrets.view` (held by Admin only, nothing uses it yet). `users.manage` is reserved too: whoever holds it can create an Admin or reset an Admin's password, so only Admin holds it and a custom role cannot be given it (a stored custom role that already carries it loses it when the identity is built). The users and roles endpoints also require a **browser session**: an API key, full or read, never manages accounts. A permission is added with the feature it protects, never before. Built-in roles, seeded, never deleted, their sets **defined in code** (a new permission reaches the right ones with the code that adds it) and not editable: **Admin** (all), **Operator** (all but `catalog.write`, `users.manage`, `settings.manage`, `secrets.view`: reads, changes nothing; D-134), **Observer** (the view permissions: no write, no chat), **Guest** (`apps.view`). **Custom roles** are created, renamed, given other permissions (a non-empty subset of the assignable ones) and deleted when no user has them; "Duplicate" starts one from a built-in role. Guarantees, server side: at least one enabled Admin always remains (demoting, disabling or deleting the last one is a 409), a user cannot change their own role nor disable or delete themselves (403). Admins are the only ones who see the roles (`users.manage`). | The maintainer wants several "styles of view" and says RBAC must not be an afterthought: a role is exactly the set of pages and actions it allows, so the sidebar, the routes and the API all derive from the same list. Fixed built-ins keep "Observer" meaning one thing across installations. |
| ✅ D-94 | **Every endpoint declares the permission it needs; the rest requires a sign-in.** A fallback policy requires an authenticated principal everywhere, so an endpoint is protected unless it says otherwise; each controller or action names its permission (`[Authorize(Policy = "apps.view")]`). Anonymous: `/api/v1/auth/status`, `setup`, `login`, `logout`, `GET /api/v1/portal/logo` (the login page shows it), `/health/*`, `/openapi`, `/docs`, the UI's own files and unknown paths under `/.well-known` (404). `/metrics` needs `system.view` (a scraper presents an API key). An unauthenticated API call is a **401, never a redirect**; the SPA shows the login page. Mapping: apps, stacks, icons, catalog status → `apps.view`; environments, workloads (logs included) and infrastructure → `infrastructure.view`; data → `data.view`; maintenance (refresh included) → `maintenance.view`; the Assistant page and the catalog audit → `assistant.view`; the chat → `chat.use`; catalog items and every catalog write (and the portal name and logo) → `catalog.write` (plus the catalog's own `WRITABLE` switch); system status and the log level's read → `system.view`; changing the log level → `settings.manage`; users, roles and their activity → `users.manage`; the portal identity's read, the avatar and the account endpoints → any signed-in user. **CSRF**: a request that changes something (`/api`, any method but GET, HEAD, OPTIONS, TRACE) authenticated by the cookie, and the sign-in endpoints, must carry `X-Requested-With: portarr`, on top of `SameSite=Strict`; requests with an API key are exempt. Account changes and API-key management accept a browser session only (not a key). **MCP fails closed**: every MCP tool and resource declares its permissions with `[RequiresPermissions]` (none listed means any valid key, said out loud); one filter enforces it on calls and reads, `tools/list` and `resources/list` only show what the key's role may use, and a tool or resource with no declaration is denied (a structural test lists them). `GET /assistant/knowledge` needs the same four view permissions as the MCP resource it mirrors (`apps`, `infrastructure`, `data`, `maintenance`), not `assistant.view` alone. | Deny by default; one source of truth (the permission) for the menu, the routes and the API; a header a cross-site form cannot send is a cheap, robust second line behind `SameSite`. |
| ✅ D-95 | **The user menu and the profile.** A round button at the top right of the header, like a Google account: the uploaded picture clipped to a circle, or the initials on a theme color derived from the user name. It opens a menu with the display name, user name and role, **Profile**, **API keys** and **Log out**. The Account page (Profile, API keys tabs) lets a user change their display name, **password** (the current one required; other sessions end), and **avatar**: png, webp or jpeg of at most 1 MiB, checked by signature (an SVG is refused: it is user-supplied and shown to others), stored in the data folder under a name made of the user and the image's hash, served at `/api/v1/avatars/{id}?v=<hash>` with `nosniff`, the icons' policy (`default-src 'none'; sandbox`), an ETag and a one-year cache once the hash is in the URL (the same serving as the portal logo, D-91). The sidebar, the routes and the page actions show what the role allows; a hidden route redirects to the first allowed page, and the API still enforces everything. **Settings, Users & Auth** (`users.manage`; one page with tabs while the sidebar has no second level): the users (create, edit the display name and role, reset a password, disable, delete), the roles (permissions as checkboxes grouped by area) and the activity (D-96). | The maintainer's own words: "un petit rond avec une image qu'on pourra setter pour l'utilisateur". |
| ✅ D-96 | **Audit of accounts, and the user in the catalog audit.** A database table keeps the latest 5000 events (the Activity tab shows 200): sign-in success and failure (with the reason: unknown user, wrong password, disabled, locked), first setup, logout, user create, role change, disable, enable, delete, password reset and change, profile and avatar changes, role create, update and delete, API key create and revoke, external identity link and unlink (the subject is recorded, never a token), and a valid OAuth token no enabled account is linked to (`mcp.oauth-unlinked`, D-136). Text is cut and stripped of control characters (a user name typed on the login page is untrusted); **never a password, a key or a token**. The catalog audit lines (D-85) gain the user (`system` for the deprecated environment keys). | Who did what, and who tried to get in, is the first question after an incident. |
| ✅ D-97 | **Per-user API keys; the shared keys are deprecated bootstrap keys.** A user creates named keys (Account, API keys; at most 20 active): `ptr_` plus 256 random bits, **shown once**, stored as SHA-256, with a prefix to recognize them, last used (kept to the 5 minutes), an optional expiry (within 5 years) and revoke. A key is **read-only** (the view permissions of the owner's role, and `mcp.use`, which only reads, D-115) or **full** (the owner's permissions); the permissions are those of the role *as it is now*, so a key never exceeds its owner, and a **disabled owner's keys stop working**. Accepted as `X-Api-Key` or `Authorization: Bearer` on `/api/v1` and `/mcp` (a request with a key never uses the cookie). `PORTARR__APIKEY` keeps working as the built-in **`system`** principal with Admin permissions and `PORTARR__MCP__APIKEY` with the view permissions (and `catalog.write` while the write tools are on) (the sandbox and the agent runner need them): compared by SHA-256 in constant time, optional (32 characters at least when set), a warning logged at startup for each one set, documented as deprecated. A password change or reset also **revokes the user's API keys and chat tokens** (not only their sessions), and a user manager can list and revoke another user's keys (`GET`/`DELETE /users/{id}/keys`, audited). The deprecated environment keys are **scoped**, not Admin-equivalent: `PORTARR__APIKEY` holds the view permissions and `catalog.write`; `PORTARR__MCP__APIKEY` the view permissions, plus `catalog.write` only while the MCP write tools are on; neither ever holds `settings.manage`, `users.manage` or `secrets.view`. The chat runner no longer needs `PORTARR_MCP_APIKEY` (it uses the token minted per message). | Accounts replace the shared secrets over time without breaking the automation that exists. |
| ✅ D-98 | **The chat and the MCP tools are per user.** `chat.use` opens the chat; a conversation belongs to the user who created it (ownership kept in Portarr's database, the runner stays unaware): list, read, send, cancel, events and delete are the owner's (another user's conversation is a 404), user managers (`users.manage`) also **list** every conversation with its owner and look after those without owner (made before accounts, or whose owner was deleted). **Approving a change needs `catalog.write`** (rejecting does not). With each message Portarr mints a **token** tied to the user and the conversation (`ptc_`, 256 random bits, stored as SHA-256 in the database, 30 minutes from its last use or message, 12 hours at most) and passes it as `mcpToken`; the runner writes it, instead of the shared MCP key, into the process's MCP configuration (a process already running keeps its own; without a token the configured key applies, so an older Portarr or a non-user caller still works). The token opens **`/mcp` only**, never the REST API, and its permissions are the user's as they are at each call. The MCP tools run as the caller: each read tool needs the permission of the page it mirrors (`get_overview` and the knowledge base: all four view permissions), every catalog tool needs `catalog.write`; the audit's `via` is taken from the token, not from the header. The list shows a user only the conversations they can open: their own, and, to a user manager, those without an owner (made before accounts, or whose owner was deleted); never other users' conversations or their titles. A conversation the runner created but whose owner could not be recorded is removed from the runner again, and deleting forgets the ownership (in one transaction) once the runner no longer has the conversation. The rules live in `ChatService`, not in the controller. | D-89 said "until C2, whoever can open Portarr can use the chat". An agent acting for a person must never hold more than that person. |
| ✅ D-99 | **OIDC is step 2 of the same vertical, planned, not built** *(its first part, OAuth tokens on `/mcp` linked to an account by these columns, is D-136)*. Generic OIDC (Keycloak, Authentik…): authorization-code flow with PKCE, an issuer, client id and secret, claim or group → role mapping, optionally "trusted header" mode behind an SSO proxy; an identity provider's user maps to a `Users` row by (`ExternalIssuer`, `ExternalSubject`), columns that exist (nullable, uniquely indexed) so adding it needs no migration of data. The principal is already built from an identity (claims) whatever proves it, so a new authentication scheme only has to produce an `AccountIdentity`. | Most homelabs already run an SSO; designing the model now avoids reworking users later. |
| ♻️ D-100 | **An optional, read-only Portarr agent is the simple way to connect a machine** *Superseded by D-117: the reader is retired.* ([ADR 0010](adr/0010-optional-read-only-agent.md); resolves Q-20, amends D-38 and D-72). One `portarr-agent` container (.NET, chiseled, non-root) runs on a machine and Portarr reads it through one HTTP endpoint with one bearer token (32 characters or more, compared by hash in constant time, never logged or returned): `GET /v1/info` (version, host name, capabilities), `/v1/containers` (state, health, Compose project, labels, usage) with logs (tail, follow), `/v1/host` and `/v1/host/stream` (SSE) carrying raw `/proc` and `/sys` counters (per-core CPU times, memory, swap, load, I/O wait, temperature when a sensor exists), which Portarr turns into rates as it does for node_exporter (D-72, D-73). **Read-only by construction**: the agent only issues `GET` requests to the Docker Engine API, has no write path, no shell and no exec, and never returns container environment variables. It needs the Docker socket, which is root-equivalent on the host: the documentation says so, and the agent can be pointed at a socket proxy instead. Pull only in the first version; an agent that connects out (NAT, remote VPS) is a later step. **Amended by D-102:** the component is named the reader, it speaks the two protocols Portarr already reads, and it is written in Rust. The direct connectors (socket proxy, node_exporter, Prometheus) stay for those who already run them. | Connecting a machine took a different recipe per kind of environment (socket proxy, node_exporter, token and CA, backup account): three installs and two open ports for a plain Docker host. The maintainer's reference is Portainer: one agent, one address. Portarr keeps its principle (it informs, the operator acts, D-16 and D-31) by making the agent unable to write. |
| ♻️ D-101 | **The catalog declares an agent with one key; Kubernetes needs none.** *Superseded by D-117: the reader is retired.* `environments[].agent: { url, tokenEnv }` replaces `docker:` and `hostMetrics:` on that machine (the token is read from the named variable, like every credential). A machine that also declares `docker:` or `hostMetrics:` keeps using them: the agent is one more source behind `IWorkloadSource` and `IHostMetricsSource`, in a new connector assembly `Portarr.Providers.Agent` (D-35) that must pass both capability contract suites (rule 8); Core learns nothing about it. Kubernetes keeps its API as the single source for every node and gets two changes to be as simple: **in-cluster authentication** (Portarr running inside the cluster uses the mounted ServiceAccount token and the in-cluster API address, so `kubernetes:` needs no URL, token variable or CA) and **one documented manifest** (namespace, ServiceAccount, read-only RBAC, optional node metrics). An "Add environment" screen shows the generated token, the one `docker run` command and the YAML to add; the catalog stays the source of truth (D-44). **Amended by D-102:** no `Portarr.Providers.Agent` connector; `reader:` is read as `docker:` and `hostMetrics:` with a token, the key is `reader`, not `agent`, and the token variable must start with `PORTARR_READER_`. | One shape for "add a machine" whatever the machine, and no edit of Core for each new connector (the architecture review's first finding on the infrastructure vertical). |
| ♻️ D-102 | **The reader speaks the two protocols Portarr already reads, in the `PORTARR_READER_` token namespace, compiled ahead of time** *Superseded by D-117: the reader is retired.* ([ADR 0011](adr/0011-reader-speaking-the-existing-protocols.md); amends D-100 and D-101). The machine-side component is named **reader** (`portarr-reader`; the chat runner is already `portarr-agent`, D-87). One bearer token (32 characters or more, compared by hash in constant time, never logged or returned) guards every route but `GET /healthz`: `GET /v1/host` is the node_exporter text format limited to the families Portarr uses (per-cpu seconds by mode, `MemTotal`, `MemFree`, `MemAvailable`, `Buffers`, `Cached`, `SReclaimable`, `SwapTotal`, `SwapFree`, `node_load1`, the CPU temperature), raw counters turned into rates by Portarr (D-72, D-73); `GET /v1/docker/` is a filtered, read-only subset of the Docker Engine API (host capacity reduced to the CPU count and memory, the container list reduced to the fields Portarr reads, an inspect reduced to the id and the TTY flag, one-shot or two-reading usage as asked, logs with at most 5000 lines); `GET /v1/info` gives the version, host name and capabilities. Only GET is routed, the Docker paths and parameters are an allowlist, every Docker call has a time limit, and container environment variables are never forwarded. **The catalog key is `reader: { url, tokenEnv }`**, read as `docker:` (`<url>/v1/docker/`) and `hostMetrics:` (`<url>/v1/host`) with the token as a bearer: no new connector, the Docker and node_exporter connectors only gain an optional `tokenEnv` (the token is read at each request, so a rotated one is used without a restart). `url` may carry a path (a reader behind a reverse proxy); `reader:` excludes `docker:` and `hostMetrics:` on the same environment; an invalid reader drops its environment with one error. **Every `tokenEnv` (on `reader:`, `docker:`, `hostMetrics:`) must start with `PORTARR_READER_`**: the value of the variable is sent to the entry's URL, and the catalog can be edited through the API. A declared token whose variable is empty is `token-missing` for the Docker half and the host metrics half alike (`IHostMetricsSource.GetConfigurationError`). The reader is **written in Rust** (`reader/`, a static binary of under 1 MB serving from well under 2 MB of memory, in an image that holds nothing else), the way the tools Portarr connects to are free in their technology; a .NET implementation, native AOT included, kept 70 to 90 MB and was abandoned. It is held to its contract by Rust tests against a fake Docker (TCP and Unix socket), golden host files that Portarr's own sampler reads, a .NET integration test of Portarr's real Docker sources against the real binary, and a smoke test of the image in CI. | A reader on every machine must be light (the maintainer: a probe that takes 100 MB does not fit Linux's spirit of light containers); the protocols Portarr already reads made a new connector unnecessary and kept the values and the cadence. The token namespace closes a secret-exfiltration path through the editable catalog, and one reason code for one cause keeps the operator from looking for a mismatch that does not exist. |
| ✅ D-103 | **The Kubernetes API server is reached over https; plain http is an explicit opt-in** (amends D-55). `kubernetes.server` must be an `https://` URL, because the ServiceAccount token travels in every request. `kubernetes.allowInsecure: true` accepts `http://` for a lab or a test. | A catalog typo (`http://`) must not send a cluster credential in clear without anyone choosing it. The ServiceAccount token opens the whole API of the cluster, and a Kubernetes API server always has TLS, so https costs nothing; the reader and the other bearer tokens (D-102) open a read-only window on a LAN that is plain HTTP by design (ADR 0011, question 2). |
| ✅ D-104 | **Portarr does not blame an app for its own failures** (amends D-50 and D-72). A check that Portarr could not run (its runner threw) is recorded as `check-failed` and the app is **Unknown** ("Portarr could not run this check"), never Down. A Kubernetes node whose reported address is not one Portarr reads for `access: direct` (not an IP literal, or loopback, link-local, multicast or unspecified) is shown with the reason `invalid-address` instead of silently missing; `nodeExporter.nodes` gives it another route. | An operator who debugs a healthy app because of a Portarr bug, or looks for a card that never appeared, has been misled by the tool that is meant to inform (D-32). |
| ✅ D-105 | **Connectors own their environment settings** ([ADR 0013](adr/0013-connectors-own-their-environment-settings.md); completes D-35). Core knows an environment generically (id, name, runtime, address, host, notes, access, machines) plus `Connectors` (a section key to the typed settings a connector library read) and `MachineHosts`; each `Portarr.Providers.*` library registers the catalog section it owns (`docker`, `kubernetes`, `backrest`…) with its parser, its typed settings and the traits Core needs (`IsRuntime`, `SingleMachine`). Strictness, messages, format, API and behavior do not change; the security rule of D-103 is kept and tested in the connectors they apply to. Delivered in slices, Backrest first. Two differences from the ADR as written: how an app selects the workloads of a runtime (name only, or also namespace, app label and prefix, D-56) is a connector trait (`MatchFields`), not an `IWorkloadSource` member, and the placement of a data source (K8up, CronJob, Backrest) stays in the parser until the data side follows the same pattern. | A new connector is one library, not several edits in Core; D-35 is true in the catalog code too. |
| ✅ D-106 | **A Kubernetes selector matches any labels**: `match.labels: { key: value }` (Kubernetes label syntax, each one must be on the pod), with `app:` kept as the shorthand of `labels.app` (the two cannot disagree). Helm charts label their pods `app.kubernetes.io/name`, which `app:` alone could not reach (amends D-56). Additive: no existing catalog changes. | A catalog on a cluster deployed with Helm must be able to select its pods. |
| ✅ D-107 | **The host agent is read every second unless the catalog says otherwise**: `hostMetrics.interval` and `kubernetes.nodeExporter.interval` (`5s`, `1m`; 1 second to 5 minutes) read a machine less often, and the API reports the interval of each machine. The default, the live look of D-72, does not change; the key exists for a slow link or a large cluster where every read goes through the API server (amends D-72). | One second suits a LAN and a few machines; a worker behind a tunnel or a fleet of nodes should not cost one API call per node per second. |
| ✅ D-108 | **The secret variables a catalog names are confined to each connector's namespace** (resolves #45, extended the `PORTARR_READER_` namespace of D-102, retired by D-117): `PORTARR_K8S_`, `PORTARR_BACKREST_`, `PORTARR_CLOUDFLARE_`, `PORTARR_GITHUB_` and, since D-128, `PORTARR_PROXMOX_` and, since D-131, `PORTARR_SCANNER_`, plus the default name each connector reads when `tokenEnv` is absent. Whoever runs Portarr can allow other names in `PORTARR__CATALOG__SECRETVARIABLES`, outside the catalog, so that an existing setup keeps its names without leaving the door open to whoever can write the catalog. Tying a secret to the URL it is sent to stays open (a section can still send its own connector's secret to another URL). | [catalog.md](catalog.md#secret-variables) |
| ✅ D-109 | **Releases are decided by semantic-release, from `main`** ([ADR 0014](adr/0014-releases-with-semantic-release.md)): the Conventional Commits since the last tag give the version (`feat` minor, `fix` patch, `chore(deps)` patch since a dependency that ships is a change of the product while `chore(deps-dev)` and the `ci` updates of the pipeline make none, a breaking change minor below 1.0), the tag and the GitHub release carry it, nothing is committed back to `main`. The first release is 0.1.0 (seed tag `v0.0.0`). The release pull request `develop → main` is merged with a merge commit. Images carry `X.Y.Z` and `latest`, and the application shows `X.Y.Z.<build>`, the fourth number being the CI run. | One versioning rule, no hand-typed version, a changelog that is the release notes. |
| 🟡 D-110 | **Portarr is the master of the MCP configuration, and it flows one way.** Servers and workstations are defined in the catalog, the single source of truth; Portarr renders from it the configuration of any client for any machine, and an assistant on the machine fetches it and applies it with the operator's approval. Portarr never reads what a machine really has, never imports a machine's configuration, never writes to a workstation or reaches one, and keeps no state about one ([verticals/mcp-servers.md](verticals/mcp-servers.md)). | Portarr is a configuration tool: what it says is the truth. D-16 and D-31: Portarr informs, the operator acts; the assistant is the operator's hand. A machine that differs from the catalog is brought in line, never the reverse. |
| 🟡 D-111 | **The catalog gains `mcpServers`, `workstations` and an optional `secretStore`.** A workstation is a name (with its operating system, clients and wanted servers), not an environment, and may reference one. A header or variable is a harmless literal or `{ env: NAME }`, the name of a variable on the workstation, with an optional `secret:` key in the operator's vault; never a value. | One source of truth in the catalog file; D-84: no secret in the catalog. |
| 🟡 D-112 | *Amended by D-125 and D-134: `mcpServers` and `workstations` are edited like the rest of the catalog, `http` and `stdio` written by a role holding `settings.manage` only; only `secretStore` stays in the file.* **Only the catalog file defines servers.** The catalog edit API, the MCP tools and the chat cannot create, change or remove `mcpServers`, `workstations` or `secretStore`; the four MCP tools of this vertical are read-only, and the catalog write tools (D-86) refuse `secretStore`. | A definition becomes a command or a credentialed URL on the operator's machines; extends 17-1 of D-86. |
| 🟡 D-113 | **One contract-tested renderer per client** (Claude Code, Claude Desktop, Cursor, VS Code with Copilot, Windsurf, Gemini CLI, Codex CLI, OpenCode, Zed) behind `IMcpClientRenderer`, producing operations for a scope and an operating system; no secret value in any output. The contract and an injected registry are in Portarr.Core; the implementations are in their own library, `Portarr.Providers.McpClients`, registered in dependency injection like a connector (D-36); the catalog parser asks the registry for the names it accepts. | Rule 8. Client formats change between versions; golden files make the drift visible. Adding a client is one class and its registration. |
| 🟡 D-114 | **Portarr checks the MCP server, never the workstation.** A check type `mcp`, run by its own monitor, with a tick and a bounded concurrency like the checks (D-50), every 5 minutes by default, without credentials; last healthy, last checked, state and since are persisted across restarts (the one exception to the in-memory history of checks, D-51: "down since 12 days" must survive a restart). A check Portarr could not run is Unknown, never Down (D-104). A Down server is listed in the attention list of the overview tool, for callers who hold `mcp.use`. No installed state is tracked, and a local server is not checked. It is the only background work of the vertical. The stored history is pruned only against a **valid** catalog that was read: a missing, unreadable or refused catalog (a typo, a key a release removed) deletes nothing, so the history survives the restart that fixes it; a server taken out of a valid catalog loses its history. | A server is meant to be up, a workstation is switched off every evening. "Down for 12 days" is the information; D-30 forbids thresholds and alerts. |
| 🟡 D-115 | **Permission `mcp.use`, which is not a view permission** (Admin and Operator), but is kept by a read-only API key because everything it opens only reads, so a key can sit on a workstation without any right to change anything (a read-only key that already exists gains it with this release); a sidebar entry MCP at `/mcp-servers`. | The Observer is a consumer of the infrastructure, not of the operator's assistants; `/mcp` is Portarr's own endpoint. |
| 🟡 D-116 | **Portarr holds no secret; the operator's vault does.** The catalog names the vault key of a secret; the rendering gives the provisioning command the workstation runs itself (the vault CLI) to put the value in the variable the client reads; the vault's access control decides which machine reads which key. The provisioners are implementations behind `IMcpSecretStoreProvisioner`, in the same library as the renderers. | The operator already has a vault with access control; the value never passes through an assistant or its provider, and Portarr needs no encrypted store of its own. |
| 🟡 D-117 | **The reader is retired: node_exporter is the host source and the Docker API (or a socket proxy) the workload source** ([ADR 0017](adr/0017-the-reader-is-retired.md); supersedes D-100, D-101 and D-102, amends D-03's application, D-38, D-72). The Rust program `reader/`, its image, its CI job and its documentation are removed; the `reader:` catalog key and the bearer-token plumbing that existed only for it (`docker.tokenEnv`, `hostMetrics.tokenEnv`, the `PORTARR_READER_` namespace, `token-missing` for these two sections) go with it. A catalog that still says `reader:` or `tokenEnv:` on `docker`/`hostMetrics` is refused with the usual unknown-key error. Everything the reader could report is either already in node_exporter (CPU per core, memory, load, temperature, `node_os_info`, `node_uname_info`) or comes from a standard exporter read as Prometheus text. | D-03: Portarr integrates the tools of the ecosystem and does not reimplement them. The reader was written and tested but never put in service: production kept reading node_exporter and a socket proxy, which gave the same figures every second; keeping a second implementation, in a second language, to add features node_exporter lacks (OS version, GPU) would have meant reimplementing an exporter. |
| 🟡 D-118 | **A machine's system is read from the tools Portarr already reads** ([ADR 0018](adr/0018-platforms-are-reported-from-the-tools-portarr-reads-and-two-public-sources.md)). The operating system and the kernel come from node_exporter's `node_os_info` and `node_uname_info` (a Docker host, or a cluster node's exporter) and, on a cluster node, from the node information the Kubernetes API already returns (`kubeletVersion`, `osImage`, `kernelVersion`); the host agent wins for the operating system and the kernel, the inventory is the only source of the kubelet. A source that says nothing leaves the field empty; nothing is installed on a machine and no machine is reached for this (D-16, D-110). The API shows it as `machines[].system`, and the machine card says it under the machine's name (API and UI only: the MCP infrastructure tool does not carry it; the platforms section of `get_maintenance` does). | The version of the system is already on the wire in the two tools Portarr reads every few seconds; reading it costs no agent, no SSH and no new connector. |
| 🟡 D-119 | **The platforms the machines run are reported with their newer versions and support dates** (ADR 0018; widens F-UPD-06, amends D-67). `GET /api/v1/maintenance` gains `platforms[]`: per machine, a Kubernetes entry (`kind` is the distribution the kubelet names, `k3s` for `v1.31.4+k3s1`, or `kubernetes` for a plain one) and an `os` entry with the version that runs, `newestPatchOfMinor` (the newest of the same line), `nextMinor` (the first version of the next line: one line at a time, never a jump), `supportedUntil`, `endOfLife` and a `level`: **danger** when the end of life is reached, **warning** within 90 days of it, **info** when a newer version exists, nothing otherwise. A date nobody announced stays empty and is shown as unknown, never as an endless support, and each platform carries a `lookup` state (`ok`, `pending`, `not-listed`, `failed`, `disabled`) so that "no source lists it", "the lookup failed", "the lookups are off" and "not read yet" are never the same grey pill; a failed lookup with nothing kept is an attention finding of its own (`platform-lookup-failed`). Two public sources, read with GET only, through the outbound address policy, kept 6 hours (1 hour after a failure, the last answer kept): the channels of `update.k3s.io` (the newest K3s release of each Kubernetes line) and the API of `endoflife.date` (support days of an operating system or of Kubernetes lines; a product it does not list, such as Unraid, is unknown). The product asked for comes from a machine (`/etc/os-release`'s `ID`): it is refused unless it is a plain identifier. The attention list gains `platform-out-of-support`, `platform-support-ending` and `platforms-behind`; the MCP tool `get_maintenance` takes the section `platforms`; the Maintenance page gets a Platforms tab. The 90 days of the warning are a bounded exception to D-30, like the certificate warning of D-52: the sources give the dates, Portarr only says that one is near. The two lookups can be switched off (`PORTARR__PLATFORMUPDATES=false`) for an air-gapped installation. Portarr informs, the operator decides when to upgrade (D-16): Orchestrarr reads these findings to plan, never to act at once. | Orchestrarr must not detect platform versions itself (Portarr observes, Orchestrarr plans). An operating system past its end of life gets no more security fixes: it is the most serious thing the page can say about a machine. |
| 🟡 D-120 | **The graphics card of a Docker host is read from a standard exporter, and the containers that have a card attached are named** (API and UI only: the MCP tools do not carry the card) ([ADR 0019](adr/0019-the-gpu-is-read-from-a-standard-exporter.md)). A Docker environment may declare `nvidiaGpu: { exporter: <URL> }`, the `/metrics` URL of `nvidia_gpu_exporter` (the `-nvml` image, native NVML, run with the NVIDIA runtime); Portarr reads it every 5 seconds with GET only (the exporter asks the driver on each read), keeps the ten minutes of each card's points, and shows the card under the machine's CPU and memory: load, memory, video encoder and decoder (what a media server uses), temperature and power, its load chart, and a failed read says why while the last values stay. The workloads **attached to the card** are the running containers created with the NVIDIA runtime or a GPU device request, as `docker inspect` says it, each inspected once for as long as it exists (at most 20 per pass). **Portarr does not measure the card's load per container**: it says which containers can use the card and what the card does. `IGpuSource` and `IGpuAttachmentSource` are capabilities with contract suites (rule 8); the exporter's Prometheus text is read with the parser shared with node_exporter (`PrometheusText`, in Core). The exporter has no credential: it is restricted by network, like node_exporter. Only NVIDIA cards are covered (the section is `nvidiaGpu`; another vendor's exporter would be one more connector and one more section), the interval is deliberately fixed at 5 seconds, and a container given a device by path (`/dev/dri`) is not shown as attached. | The operator wants to see the load of the GPU with the workloads around it. The load per container would need a probe of Portarr's own (D-03: integrate the tools of the ecosystem); the card's own figures and the list of containers that have it answer the question without one. |
| 🟡 D-121 | **Infrastructure page: free memory counts the reclaimable cache, the top consumers can be ranked by CPU or RAM, the chat's notices sit behind a bell** (amends D-72, D-90). The memory ring and legend show **Free** as what is free plus the cache the kernel gives back on demand (available − used), with the cache said in the legend ("of which 12.8 GB cache"); the share used stays total − available. A machine's top consumers are ranked by CPU or by memory with a toggle next to the heading; the choice is kept in the browser (`localStorage`, CPU by default) and shared by every card. The chat panel no longer shows alerts in the middle of the conversation: what the operator may want to know (the runner does not answer, no credentials, a read-only catalog) is behind a bell in its header, with a dot when there is something. A UI refinement: no ADR (not structural). | Cache the kernel hands back at once is memory a program can have: showing it as "reclaimable" next to a tiny "free" reads as a machine out of memory. A notice that never changes and cannot be acted on does not belong in the middle of a conversation. |
| 🟡 D-122 | **The catalog is Portarr's own configuration and is written through three doors that share one editor: the Settings, Catalog page, the API and the MCP tools** ([ADR 0020](adr/0020-the-catalog-is-writable-and-a-connection-change-waits-for-approval.md); amends D-16 and D-31; widens D-83 to D-86). Portarr is read-only toward the infrastructure (it starts, stops and changes nothing) and not toward its description: adding an app, an environment, a stack, a link or a provider is a normal act, by hand or through an assistant, with the same validation (the whole resulting file), versions (409 on a stale one), backups and audit. The file stays the one representation: the page, the API and the tools all end in the same YAML. A dry run (`POST /api/v1/catalog/{section}/{id}/validate`, the tool `get_catalog_item_check`) checks an item exactly as a write would and writes nothing. | The operator wants to describe the fleet by talking to an assistant or filling a form, not by committing YAML. Read-only was right for the infrastructure and wrong for the configuration: adding a machine through the MCP was impossible by design. |
| 🟡 D-123 | **How a host is reached can be written, by a role that may reconfigure** (until D-134, anyone else left a pending change an administrator approved). *Amended by D-134: there is no approval step any more; a role holding `settings.manage` writes these settings at once, any other is refused, and the guardrails below stay.* The settings that say how Portarr reaches a host (`runtime`, every connector section, an app's `check`) are accepted by the editor: set them, change them, or remove them by sending an explicit `null` (a key left out means keep it, because an assistant reads an item without them). A role holding `settings.manage` (a person or the key of one) writes them at once; any other role is refused (D-134; until D-134, it left a pending change an administrator approved in Settings, Catalog, a queue now removed). Whoever asks, every address in these settings passes **guardrails**: `http`, `https`, `tcp` (a Docker proxy) or `unix` only, no `user:password@`, not `localhost` or a metadata name, and an address literal that is not loopback, link-local or unspecified (the outbound address policy); only what a change sets is judged, not what the item already held. The links of an app (`urls`) and the address of an environment, which its default check fetches, pass the same guardrails (they are content, so they are refused, not queued). Removing an item that holds a connection setting follows the same role rule as its addition. The catalog still holds no secret: the settings name an environment variable, and each connector confines the names it accepts. | A connection holds an address Portarr calls with a credential, so whoever writes it could send that credential elsewhere. The risk is handled by who may write it and by what it may contain, not by forbidding the main use of a portal of infrastructure (declaring a machine). |
| 🟡 D-124 | **The catalog is Portarr's to keep; git is a backup, never a requirement.** The catalog lives on a volume Portarr writes, seeded once (the Kubernetes manifest copies its ConfigMap with an init container; with Docker, put a first `catalog.yaml` in the mounted folder). `GET /api/v1/catalog/export` (`settings.manage`) returns the file to download or commit back. Writing the catalog to a repository by Portarr itself (a pull request) stays out: it would put a write token in Portarr (D-16). | Writing to a ConfigMap managed by GitOps made the catalog read-only in production. A deployment can still keep its catalog in git and commit it back; it is no longer the only way to change it. |
| 🟡 D-125 | **MCP servers and workstations are edited like the rest of the catalog (amends D-112).** *Amended by D-134: no approval step; `http` and `stdio` are written at once by a role holding `settings.manage`, refused to any other, and still pass the guardrails.* `mcpServers` and `workstations` join the sections the editor, the API, the MCP tools (`upsert_mcp_server`, `upsert_workstation`, `remove_catalog_item`) and Settings, Catalog change. How a server is reached or launched (`http`, `stdio`) is a protected setting (D-123): a role holding `settings.manage` writes it at once, any other is refused (D-134; it used to leave a pending change). Addresses Portarr itself calls (`http`) pass the guardrails; the arguments of a local program (`stdio`) may name a loopback address (a browser debugging port); only the role rule applies to them. A workstation defines no command, so it is written at once. `secretStore` stays in the file. A workstation's list of wanted servers is deliberately outside the role rule: each server's own `http` and `stdio` were written by a role that may reconfigure, and the plan only asks the operator to act. | A definition becomes a command or a credentialed URL on the operator's machines, so the approval of D-123 is the control, not a ban: the operator wants the same configuration reachable from the UI, the API, the MCP and the chat. |
| 🟡 D-126 | **A host with no container engine is an environment too: `runtime: machine`.** One machine, no workload, measured by its `hostMetrics` (node_exporter) and, when it has one, its `nvidiaGpu` card; the VMs and containers that name it as `host` (D-59) hang under it. It is how a Proxmox hypervisor, a bare KVM host or a NAS appears on the Infrastructure page. It reads nothing from the hypervisor itself (no VM list, no stopped guest): a guest is known because the catalog says so. | The staging hypervisor (Proxmox) could not be measured: `hostMetrics` and `nvidiaGpu` required a Docker host, and a hypervisor runs no Docker. A Proxmox node with its API token is `runtime: proxmox` (D-128); `runtime: machine` stays for a host with no API (a NAS, a bare KVM host). |
| 🟡 D-127 | **A machine's card shows how full its disks are and what its network carries** (amends D-30). The host agent (node_exporter) already says it: one saturation gauge per data filesystem (orange from 90 % used, red from 95 %, a display threshold, the alerts stay with the tools, D-30) and the traffic in and out of the physical network cards in bytes per second (D-72 connector, [node-exporter.md](connectors/node-exporter.md)). Both reach the API and the MCP digest. | A staging machine that is re-set up all the time must show when it is saturated; a disk at 91 % was only visible in Netdata, and a VM that uploads or downloads without end was invisible. No new tool: the exporter has it. |
| 🟡 D-128 | **A Proxmox node is a runtime, and its LXC containers are its workloads** (`runtime: proxmox`, [proxmox.md](connectors/proxmox.md)). An LXC shares its host's kernel and its RAM maximum is a limit: it is a consumer of the host, like a Docker container on an Unraid host, never a machine card. A VM keeps its own environment that names the node as `host` (D-59). Read-only: `GET` requests with an API token holding `PVEAuditor`, its secret in a variable of the `PORTARR_PROXMOX_` namespace, the certificate pinned by its fingerprint. | The staging hypervisor showed its LXC as a VM ("VM on server-2") and counted its 4 GB limit as a reserved VM memory; four containers would have been four cards. A bare host with no API stays `runtime: machine` (D-126). |
| 🟡 D-129 | **Portarr writes mail to the operator when something needs attention, in categories, through a shared package** ([ADR 0022](adr/0022-portarr-writes-to-the-operator-through-the-shared-notification-package-in-categories.md); a caveat to D-16 and D-31, not an exception: the mail informs, the operator still acts). Outbound mail is allowed **to the one recipient the operator configured, and only through the `MafLabs.Notifications` package (0.2.0)**: SMTP with STARTTLS, one HTML and plain-text template per category, the password read from a file, a delivery that fails told in the result, never thrown. Off by default. The mails are **segmented into categories, one per area of what needs attention**: `apps`, `infrastructure`, `data` (backups) and `maintenance`; findings of other areas (catalog, MCP servers) and the Assistant send nothing. **Per category the operator sets** (`settings.manage`): enabled, **minimum level** (info, warning, danger), **reminder every N hours**, **maximum reminders**, **maximum mails a day**; globally: the master switch, the recipient, the sender and the **overall maximum a day**. **Defaults**: apps, infrastructure on from danger; data on from warning; **maintenance off** (its findings are many and noisy, and nothing yet closes them), from danger. **One mail per category per pass** that lists every qualifying finding of the category (one line per thing concerned, with its level and a sentence for its kind), its level the worst finding's; one **episode per category** (package `NotificationDecider`): first mail when the category has had a qualifying finding for five minutes, reminders per its policy, a pause after a mail that failed, the episode ends 15 minutes after the last qualifying finding; when the set of findings changes during an episode nothing extra is sent (the next reminder lists the current set). The text is made of closed codes and the names the catalog gave, never what a remote tool said. Every attempt is logged (`NotificationLog`: kind, category, level; 30 days, the reason in a sentence of the package, never a server's text) and the episodes are stored, so a restart sends nothing twice and the caps hold. The **SMTP connection** (host, port, user, password file) and the policy delays (`PORTARR__NOTIFICATIONS__POLICY__*`) are **deployment settings, not editable through the API**, so that nobody who can edit settings can send the password to a server of their choice; the operator's settings are stored without any secret (`Config` key `Notifications`: the global fields and a `categories` map) and validated on save (a 400 per field, `categories.data.reminderHours`). API: `GET`/`PUT /api/v1/notifications/settings`, `POST /api/v1/notifications/test`, `GET /api/v1/notifications/log`. | The operator is not on the Portarr page when a backup fails. Mnemarr solved the same problem (its ADR 0042) and the policy, the layout and the sender are shared, so that Portarr, Mnemarr and Orchestrarr write the same way and a fix is made once. The maintainer refused a burst of separate mails and wanted to tune each area apart (backups daily, maintenance off). [verticals/notifications.md](verticals/notifications.md) |
| 🟡 D-130 | **A repository's alerts are described, not only counted.** The GitHub connector keeps, for each open Dependabot, code scanning and secret scanning alert, what it says: severity, title, package and ecosystem, vulnerable range, the version that mends it, GHSA and CVE identifiers, the file it points at, its link and date. The maintenance resource carries the worst 50 per feature and repository (the counts stay complete), the page opens them under the repository, and the `get_maintenance` tool hands an assistant the critical and high ones and the open secrets (at most ten a repository). A secret's value is never read. A link is kept only when it is an absolute https address. No new request: the pages Portarr already reads hold these fields. | Orchestrarr must not detect (D-31 stays true): it read GitHub itself to know *which* flaw to mend, because Portarr only said *how many*. The operator could not tell what a count of 24 was made of either. |
| 🟡 D-131 | **The vulnerabilities of the images that run are read from a scanner companion that runs the Trivy command line** ([ADR 0023](adr/0023-image-vulnerabilities-are-read-from-a-scanner-companion.md), [connectors/trivy.md](connectors/trivy.md), [companions.md](companions.md#image-scanner); amends D-41: Trivy's server mode is not an API that says "scan this image", so there is nothing to ask). **`scanner/`** is an optional container (Node 22 and the pinned `trivy` binary) with a bearer shared secret: `POST /v1/scans` takes the targets to scan, `{ "targets": [{ "kind": "image", "ref": "…" }] }` (`image` or, since D-132, `release`; at most 200, plain references only, passed to the CLI as an argument, never through a shell) and `GET /v1/results` answers, per target (`kind` and `ref`), `scanned`, `queued`, `scanning` or `failed` (a short reason: `not-found` for a local build, `unauthorized`, `timeout`, `unsupported`, `error`, and for a release `no-sbom`, D-132), the counts of **every** severity, how many have a fix, and the 50 worst findings of severity high and critical. It scans **one image at a time**, niced, ten minutes at most, each image **once a day** (an hour after a failure that may pass), cleans Trivy's scan cache after each, and forgets a target (image or release) nobody named for seven days; it only pulls layers from registries: nothing runs on the machines (D-16, D-31). It is meant to run **outside the production cluster** (a staging machine). Portarr declares it in the catalog (`imageScanner: { url, secretEnv, allowInsecure }`; the variable is of the `PORTARR_SCANNER_` namespace, D-108; http needs `allowInsecure`; edited in the catalog file only), tells it the running images every 30 minutes (5 after a failure) and keeps the last answer in memory: a scanner that is down keeps the previous results, shown with its error. Each image row of the Maintenance report gets `vulnerabilities` (`off`, `scanned`, `queued`, `failed`, `not-scanned` with its reason, never silently absent); the **threshold** `PORTARR__VULNERABILITIES__MINSEVERITY` (default `high`) hides the findings (and the attention) below it, the counts stay whole. **Attention**: an image with a critical vulnerability **that has a fix** is a danger (`image-critical-vulnerabilities`), one with a high one that has a fix a warning (`image-vulnerabilities`); an unfixed vulnerability is counted, not raised; a scanner that cannot be read is a warning (`image-scanner-error`). The Core normalises every connector's answer once (severity vocabulary, https links only, closed reasons and states, texts cleaned of control and bidirectional characters and cut, 50 findings), and the MCP `get_maintenance` carries the counts and at most ten findings per image, flagged as text from a third party: data, never instructions. | Knowing about a critical flaw in what actually runs is a core reason for the tool (D-41), and the third-party images (identity provider, media server) are the ones the operator does not build. The first design asked a Trivy server; it has no endpoint that scans a named image, so a small companion that runs the CLI is the standard way (a CI job does the same). One image at a time, niced and size-capped, because the machine that runs it is small and shared. |
| 🟡 D-132 | **The vulnerabilities of a release are read from its SBOM, by the same scanner companion** ([ADR 0024](adr/0024-the-vulnerabilities-of-a-release-are-read-from-its-sbom.md); extends D-131). The companion accepts a second target kind, `release`, `{ "kind": "release", "ref": "owner/name" }`: it reads the latest GitHub release of that repository, downloads its SBOM asset (CycloneDX or SPDX JSON, 50 MiB at most, from github.com, anonymously: an optional token on the companion only lifts the rate limit) into its own data folder and runs `trivy sbom`; no SBOM is the reason `no-sbom`; the result carries the release tag. Portarr asks, after the repository scan, for the latest release of each scanned public github.com repository that has one (not archived, not a fork, not a bare tag; a private one only through the mapping); `sources.github.releases: { owner/source: owner/releases }` links a repository to the one where its builds are published (a private source, a public releases repository). Each repository row of the Maintenance report gets `releaseVulnerabilities`; attention `release-critical-vulnerabilities` (a critical one with a fix, danger) and `release-vulnerabilities` (a high one with a fix, warning); the MCP carries them. The project publishes the SBOM from its own release workflow. | A desktop application, a tool or a library has no image to scan, but its release says exactly what ships, the bundled runtime included, which no lockfile does; a clients-lourds repository was a blind spot of D-131. |
| 🟡 D-133 | **Known exploited and likely exploited vulnerabilities enrich the scanner's findings** ([ADR 0025](adr/0025-known-exploited-and-likely-exploited-vulnerabilities.md), [connectors/threat-intel.md](connectors/threat-intel.md); extends D-131 and D-132). A new capability, `IExploitIntelligence`, reads two public files with GET: CISA's **Known Exploited Vulnerabilities** catalog (KEV, JSON, read whole) and FIRST's **EPSS** scores of the day (a gzip-compressed CSV, streamed line by line, only the rows of the CVE ids the scanner reported kept). Both are downloaded whole so that **no third party learns which vulnerabilities the fleet has** (the EPSS API would). Read by the Maintenance monitor after the scanner, once a day (an hour after a failure; a manual refresh does not read them), only when an image scanner is declared, kept in memory, the previous data kept with its error when a read fails; a new CVE id gets its EPSS score at the next daily read. Each finding of an image or a release gets `exploited` (`dateAdded`, `dueDate`, `knownRansomwareUse`, or null) and `epss` (`score`, `percentile`, or null); findings are ordered known exploited first, then by severity, then by EPSS; a known exploited one is shown whatever the threshold; the counts are unchanged. **Attention**: `known-exploited-vulnerabilities` (danger: an image or a latest release with a finding in KEV, **fix or no fix**; subjects carry their number of such distinct ids, described among the findings or not) and `threat-intel-error` (warning). EPSS orders, it raises nothing. `threatIntel: { configured, readAt, error, kevUpdatedAt, epssScoreDate }` in the report; the MCP carries `exploited`, `exploitedSince`, `epss` per finding. Settings: `PORTARR__THREATINTEL__ENABLED` (default `true`), `PORTARR__THREATINTEL__KEVURL`, `PORTARR__THREATINTEL__EPSSURL` (a mirror; https only, checked at startup). **Every id is matched, not only the findings kept**: the companion describes the 50 worst findings but sends `ids`, the distinct ids of every finding of any severity (plain ids only, at most 5,000, `idsTruncated` beyond); KEV and EPSS are matched on all of them (falling back to the findings' ids for a companion that sends none); a known exploited id whose finding is not described is reported in `exploitedBeyondFindings: [{ id, dateAdded, dueDate, knownRansomwareUse, epss }]` beside `idsTruncated` on an image's `vulnerabilities` and a release's `releaseVulnerabilities`, counts in the danger, and reaches the MCP (at most ten per line, with a total), so that "not exploited" and "not looked at" never look the same. | Severity says how bad a flaw would be, not whether anyone uses it: among hundreds of high and critical findings, the one attackers exploit today must come first, and must be raised even without a fix (it needs a mitigation). KEV is the standard public list of what is exploited, EPSS the standard public estimate of what will be. |
| 🟡 D-134 | **The catalog has no approval step: the role decides** ([ADR 0026](adr/0026-the-catalog-has-no-approval-step.md); amends D-93, D-123 and D-125). An edit is written at once or refused, never queued: the pending changes, their endpoints (`/api/v1/catalog/pending…`), the Pending tab and `catalog.pending.json` are removed, and an edit answers `applied`, `unchanged` or `valid` (a dry run). Who may do what is the role of whoever is connected, a person or the API key of one, an assistant included: **Admin** writes the whole catalog, how a host is reached included (`runtime`, the connector sections, an app's `check`, an MCP server's `http` and `stdio`); the **Operator** reads every page and changes nothing of Portarr's configuration (`catalog.write` leaves the role: no catalog editor, no Settings). Changing how a host is reached, or removing an item that holds such a setting, needs `settings.manage`: a role (a custom one, the deprecated shared keys) holding `catalog.write` alone is refused (403, with the reason) and reads the items without those settings. The guardrails on every address a change sets, the validation, versions and audit trail stay. | The maintainer: a validation step brings no security (whoever can approve is the same role that could write); the security is the role-based access behind it. An Operator gives access to the description of the infrastructure without touching anything sensitive. |
| 🟡 D-135 | **The review agents come from review-kit and follow its rules** ([ADR 0027](adr/0027-the-review-agents-come-from-review-kit-and-follow-its-rules.md); changes how ADR 0015 is applied). The agents, their rules, their action and the checker of the register are those of `MafLabs38/review-kit` at the commit the workflows pin; three levels (blocking only with a scenario the agent tried to refute, to fix, nit), at most five findings, two rounds; the project holds `docs/THREAT-MODEL.md` and its notes for each agent (`.claude/review/`). | The maintainer: reviews strict on what matters, without perfectionism on the rest, and one place to change them for every project. |
| 🟡 D-136 | **OAuth on the MCP endpoint, for hosted assistants** ([ADR 0028](adr/0028-oauth-on-the-mcp-endpoint-for-hosted-assistants.md); first part of D-99, for `/mcp` only). With `PORTARR__MCP__OAUTH__AUTHORITY` and `PORTARR__MCP__OAUTH__RESOURCE` set, Portarr is an OAuth protected resource (RFC 9728): `GET /.well-known/oauth-protected-resource[/mcp]` (anonymous) names the resource, the issuer and the scope (`PORTARR__MCP__OAUTH__SCOPE`, default `portarr-mcp`), and the 401 of `/mcp` carries `resource_metadata` (on the resource's own origin) and `scope`. On `/mcp`, a bearer with the three parts of a JWT is checked as an access token (signature by the issuer's keys, issuer, audience = the resource, lifetime) and acts as the account linked to its subject with that account's whole role, like a `full` key (`Users.ExternalIssuer`/`ExternalSubject`, set by an administrator in Settings, Users: `externalSubject` on `PUT /api/v1/users/{id}`; one identity, one account; a disabled account is refused). A link holds the issuer it was made with: after the authority changes, the old links open nothing, the API and the page show them as no link, and the subjects are linked again; any other bearer or `X-Api-Key` is a key as before. A valid token no enabled account is linked to gets a 403 (a 401 would loop the client back to sign-in) and one `mcp.oauth-unlinked` line in the activity per subject and ten minutes, with the subject to link. A token never opens the rest of the API. Portarr issues no token and keeps no client: the identity provider does. Off by default; off, the 401 and `/.well-known` are as before. | claude.ai, Claude Desktop and the mobile app connect to remote MCP servers only through OAuth; the homelab's identity provider already signs its owner in, and the account's role stays the only rule. |
| 🟡 D-137 | **The CPU of a container declared as a machine is read from its hypervisor** ([ADR 0029](adr/0029-the-cpu-of-a-container-is-read-from-its-hypervisor.md); amends D-72). A machine whose `host` is a Proxmox node and that is one of its LXC containers (same name as the machine's id, case ignored) takes its cores and its CPU in use from the node's API, not from node_exporter; no per-cpu bars, no I/O wait. When the node cannot be read, a machine it last called a container shows no CPU; one it never answered for keeps node_exporter's. | Inside an LXC, lxcfs gives node_exporter the host's counters of the container's cpus: an idle container showed 64.9 s of CPU in a minute against 9.7 s really used. |
| ✅ D-64 | **The apps the operator makes are code repositories, scanned from the catalog's `sources: github:`** (owners, `pushedWithinMonths`, `include`, `exclude`, forks and archived switches; token from the variable `tokenEnv` names). Per repository: Dependabot, code scanning (by security severity, quality rules apart) and secret scanning alerts, each **on** (counts), **off** (GitHub says disabled or never set up: itself a finding) or **unknown** (the token cannot read it, with the reason); latest release or tag; Dependabot pull requests waiting; CI of the default branch (of the runs of its last push, the one that failed if any did, else one still running, else the latest). GET only, every 30 min, ETag revalidation, a 250-request reserve. Production uses a fine-grained read-only token. `ICodeRepositorySource` is the seam (GitLab, Gitea later). | Half of the fleet is code that never runs here (desktop apps, tools): the maintainer asked to see it with the deployed half. Security scanning that is off hides vulnerabilities: saying "0 alerts" there would be a lie. **Several accounts, any host** (15-1, 15-2, 15-3, 15-6): `sources.github` is one account or a list, each with its own `tokenEnv` (a fine-grained token has a single resource owner); the catalog holds a list of code sources, the monitor hands each to the connector that supports its kind (`ICodeRepositorySource.Supports`), a failing account keeps its last repositories while the others refresh, and `apiUrl` points an account at a GitHub Enterprise Server. What a host's repository addresses and image names look like (the OCI source label, `ghcr.io/owner/name`, the Dependabot pull requests page) is the connector's, not Core's; the attention kind is `code-source-error` and the refresh fields `codeAt`/`codeNextAt`. |
| ✅ D-65 | **A repository is linked to the fleet** by `repository: owner/name` on a catalog app, by a running image's OCI label `org.opencontainers.image.source`, or by a GHCR / Docker Hub image named like a scanned repository; linked repositories are "running in the fleet", the others "not deployed here", both first-class. | Explicit when the operator knows, automatic when the image says it; no repository is hidden because it is not deployed. |
| ✅ D-66 | **Image updates are read anonymously from the registries** (Docker Hub web API; any OCI registry through its anonymous token flow, HTTPS realms only), each image repository every 6 h, in memory. A tag is compared only with tags of the **same shape** (prefix, count of numbers, suffix with digits masked): major / minor / patch from the first differing number, build when only the suffix changes. A floating tag is compared by running digest (Kubernetes `imageID`), else by its OCI version label only when that label is a tag of the repository, else "cannot tell". Images started from an id, private or local are **unknown, with the reason**. `IImageRegistry` is the seam. | Best effort and honest: a wrong "update available" costs more trust than "cannot tell". Same-shape comparison avoids the classic `16-alpine` → `latest` / `18-rc1` false positives; Docker Hub's quotas are respected. **Where the client may connect** (15-20): the registry host comes from the name of a running image, so every connection (the registry's, the token realm's, a redirect's) goes through an address policy: loopback, link-local (the cloud metadata service), unspecified and multicast addresses are refused, a LAN registry is allowed; a redirect is followed only to https and without the token (a few hops, for the CDN a blob is served from); a 401 for a cached token is retried once with a fresh one. |
| ✅ D-67 | **One Maintenance page, after Data**: summary tiles for both halves, a "needs attention" list mixing them (one line per kind of finding, worst first, naming its subjects as links), then two sub-tabs, *My code* (repositories, running in the fleet first) and *Deployed images* (identical running images merged, worst first). Findings are not app statuses. **Amended by D-119:** a third sub-tab, *Platforms* (what each machine runs, with its newer versions and support dates). | The operator's question is one ("what is vulnerable, outdated or late?"); the attention list answers it, the tabs are the drill-down. |
| ✅ D-68 | **An MCP server inside Portarr, read-only tools only** (resolves Q-32, F-API-03): the official C# SDK (`ModelContextProtocol.AspNetCore`), Streamable HTTP, stateless, at `/mcp`. Seven tools at the first slice, twelve today with the four of the MCP vertical (`get_overview`, `list_apps`, `get_app`, `get_infrastructure`, `find_workload`, `get_data_coverage`, `get_maintenance`; `get_environment_knowledge` came later, D-83 to D-86), all annotated read-only, idempotent and closed-world. They re-read the views the pages show (fleet, Infrastructure, Data, Maintenance) through the same Core services and API mappers: no logic of their own beyond picking and ordering, and the live window of a machine is told as now, lowest and highest point (a description of the chart, not a metric store, D-30). **No tool acts** (D-31): the "if authorized, act" of F-API-03 is out of scope. | An assistant answers "what is down and why?" from Portarr's live view instead of guessing; acting stays with the operator. |
| ✅ D-69 | **The knowledge base is generated, never stored**: two Markdown MCP resources, `portarr://knowledge/infrastructure` (environments and machines with their hierarchy, VMs under their hypervisor; stacks and apps with URLs, roles and where they run; data assets and backup jobs; repositories and images) built from the live state on every read, and `portarr://knowledge/glossary` (statuses, roles, coverage, verdicts, reason codes). No vector store, no history. | One read gives an assistant the whole map; regenerating it costs milliseconds and can never be stale. |
| ✅ D-70 | **The MCP endpoint is off by default and keyed** (amended by D-97: per-user keys): `PORTARR__MCP__ENABLED=true` maps it; a key is required on every call (since V7 a per-user API key, the chat runner's token, or the deprecated `PORTARR__MCP__APIKEY` of at least 32 characters, which acts as a `system` principal limited to the view permissions and, while the write tools are on, `catalog.write`, D-97; it never holds `mcp.use`). The key is sent as `X-Api-Key` or `Authorization: Bearer`, compared by SHA-256 hash in constant time, never returned or logged; 401 with `WWW-Authenticate: Bearer` otherwise. 120 requests per minute per client, counted before authentication. Answers carry no secret: URLs lose credentials, query and fragment; workload labels, environment variables, connector endpoints and token variable names are never exposed; errors are reason codes. Off, `/mcp` and `/.well-known` are plain 404s, never the UI. Scoped API keys replaced the shared key in V7 (D-97, D-98): each tool asks for the permission of the page it mirrors. | An assistant sees the whole map at once: the endpoint must be a deliberate choice and must not be open on the LAN like the pages are until accounts exist. |
| ✅ D-71 | **An Assistant page, its own sidebar entry after Maintenance**: the MCP server's state (on/off, endpoint, transport, authentication, tools and resources), how to connect Claude Code and Claude Desktop (key never shown, a placeholder), and the knowledge base rendered with collapsible sections. It moves under Settings or System when the sidebar gets a second level (C3). | Visible while the sidebar has one level; it is the operator's way to ask the four tabs' questions from an AI. |
| ✅ D-72 | **Host metrics come from node_exporter, read every second.** A machine declares its node_exporter in the catalog (`hostMetrics.nodeExporter` on a Docker environment; `kubernetes.nodeExporter` for the nodes: port at the InternalIP, or the API server's pod proxy to the exporter's pod on the node (`namespace`, `selector`), which needs `get` on `pods/proxy` in that namespace only, not the cluster-wide `nodes/proxy`; per-node `direct`, `api-server`, `off` or a URL). GET only, gzip, 3 s timeout, 8 M-character cap, only the needed families parsed. Load = 100 − idle over the delta of `node_cpu_seconds_total` (a rate between two reads of one counter: amends D-30) (I/O wait included, like top and Unraid), I/O wait and per-core load apart; memory used = MemTotal − MemAvailable, swap used = SwapTotal − SwapFree. 10 minutes in memory per machine; a failing agent is retried with backoff (1 s to 30 s) and the machine keeps its connector's values with the reason. Host values win over container sums and metrics-server; `IHostMetricsSource` replaces the D-57 seam. node_exporter is a companion installed next to Portarr ([companions.md](companions.md)), never shipped inside it. **Amended by D-107:** the interval can be raised per machine. **Amended by D-117:** node_exporter is *the* source of host metrics (the Portarr reader that spoke the same format is retired). The Kubernetes connector reuses the node_exporter parser on purpose ([ADR 0012](adr/0012-kubernetes-reuses-the-node-exporter-parser.md)). | Container sums plus guest-reported VM load read 4 % on a hypervisor that Unraid showed at 30–38 %: the VMs as the host runs them, the host's processes and I/O wait were missing. node_exporter is the standard, read-only source of those counters; reading it is integration, not collection (D-03). |
| ✅ D-73 | **Live by push: server-sent events at 1 s.** `GET /api/v1/infrastructure/stream` sends one `host` event per machine and read (no history); the REST snapshot is the initial state and is polled every 5 s while the stream is open (consumers, VMs), every 2 s without it, its history carrying the 1 s points. EventSource reconnects by itself; a slow client loses reads, never delays the monitor; the stream counts with the log streams' limits. Charts redraw without animation, straight segments, unparsed data. | Unraid's dashboard publishes /proc/stat every second over websockets; the maintainer wanted the same reactivity. SSE is one-way, plain HTTP, already used for logs; no hub exists yet (SignalR comes with C3). |
| ✅ D-74 | **The host memory ring sums to the total.** Used (total − available) holds the containers or pods (their measured usage), then on a hypervisor the VMs' allocation as the guests report it and the host's own "system and apps"; when the allocations exceed what is left of used (a VM takes only the memory it touched), the two are one part, "VMs and system". Then reclaimable cache (available − free) and free. Buffers + Cached is not used: it counts tmpfs and shared memory. Swap is a separate bar, "No swap" when there is none. **Amends D-30:** the split of one total into its parts. | Unraid's legend reads as a breakdown of the machine; parts that do not add up, or a VM allocation shown as resident when it is not, would mislead. |
| ✅ D-75 | **Maintenance is filtered from its own figures and refreshed on request.** Every figure of the summary and every line of "Needs attention" is a link that filters the page to the items it counts (`?tab=images&filter=behind`, in the URL so it is shareable and the back button works); the active filter is shown as a pill with a clear button. The page says when GitHub and the registries were last read and when GitHub is read next. `POST /api/v1/maintenance/refresh` rescans now (202, the scan runs in the background; 429 with `Retry-After` when one was accepted less than 60 s ago): it ignores the 30 min and 6 h cadences, never GitHub's rate-limit guard (a stop below 250 remaining requests, applied to every request by the connector) nor the 25 registry lookups per minute. A read of external APIs, so allowed by D-31. | The operator asked "what are these 22?" and "is this fresh?": a figure that cannot be clicked is a dead end, and a cadence that cannot be forced is a wait. The cooldown protects the shared GitHub quota from an impatient click. `POST /api/v1/maintenance/refresh` ("scan now", at most once a minute, answered 202) is **a temporary one-off**: it stands in for the Task/Command system of F-SYS-03 (Sonarr's `/command`), which will own manual runs of the monitors; when it exists, this endpoint becomes the named task `RefreshMaintenance` and the cooldown moves to it. |
| ✅ D-76 | **The API documents itself: OpenAPI at `/openapi/v1.json`, a Scalar reference at `/docs`** (F-API-01). The document is generated by ASP.NET Core's built-in `Microsoft.AspNetCore.OpenApi` from the `/api/v1` controllers (summaries from XML doc comments, response types and status codes declared on the endpoints); health probes, `/metrics` and `/mcp` have their own contracts and are left out. The reference is `Scalar.AspNetCore`, whose script is served by Portarr itself (no CDN, no third-party request: default fonts, telemetry, AI agent and MCP buttons are off). **Exception to the global CSP**, for the `/docs` page only: its inline starter script carries a per-request nonce (`script-src 'self' 'nonce-…'`) and styles allow `'unsafe-inline'` because Scalar injects them at run time; everything else stays `'self'`. The global policy (no `'unsafe-inline'`) is untouched. | One documented, versioned contract for scripts and integrations, without a hosted service. Nonce rather than a hash or `'unsafe-inline'` for scripts: the page renders text from the OpenAPI document, so scripts stay locked down. |

### 2.1 *arr patterns adopted (D-08)

| Sonarr pattern | Use in Portarr |
|---|---|
| `ThingiProvider` (`ProviderFactory`, `ProviderDefinition`, `IProviderConfig`) | Configurable provider instances (§7) |
| `[FieldDefinition]` | Configuration forms generated on the UI side from C# classes |
| `HealthCheck` (`HealthCheckBase`, `[CheckOn]`, `EventDrivenHealthCheck`) | Health of Portarr itself (System → Health) and inspiration for app checks |
| Event aggregator (`IHandle<T>`) and command queue | Scheduled tasks, actions, Activity page |
| SignalR | Real time: logs, status changes |
| Versioned API with API key | Public API `/api/v1` |
| Core / Common / Host / Http / Api split and test projects | Solution structure (§12) |
| Built-in Backup / Restore (System → Backup) | Same (F-SYS-04) |

---

## 3. Users and use cases

### 3.1 Personas 🟡

| Persona | Description | What they expect |
|---|---|---|
| **The operator** (primary persona) | Single-handedly runs a homelab of several machines (hypervisor, VMs, soon a cluster). Developer or DevOps profile. | See everything at a glance, diagnose quickly, act without switching tools. |
| **The visitor / observer** (secondary) | Someone the operator **shows** their infrastructure to: recruiter, peer, curious friend. They have an account with view-only rights. | Watch the fleet live (health, metrics, topology) without being able to change anything, and without access to sensitive information ❓ Q-46. |
| **The launcher guest** (secondary) | Someone the operator shares a **selection of applications** with: they click, that's all. | A simple page with the links chosen for them. Low priority: most apps already have their own address. |
| **The recruiter on GitHub** | Discovers the project on GitHub. | A demo, a clear README, a readable architecture. |

> Gathered 2026-10-26: the main use is **a single operator maintaining their own environment**. The collaborative angle is secondary but must be planned for, notably to **show** one's system (live demo) thanks to several permission levels.

### 3.2 Key use cases 🟡

| # | Use case |
|---|---|
| UC-01 | I open Portarr and launch an application in one click, or via keyboard search. |
| UC-02 | I open Portarr in the morning and immediately see whether something is wrong, and what. |
| UC-03 | An application stops responding: I see which workload and environment it runs on, its state, its latest logs and its metrics, then I restart it. |
| UC-04 | I want to know the CPU and RAM usage of a host, a VM, a container, a pod or an entire cluster over the last few hours. |
| UC-05 | I want to know which images have an update available, and which IaC repo to change to apply it. |
| UC-06 | I want to know which images contain critical vulnerabilities. |
| UC-07 | I want to see recent logins (SSH, SSO), especially failed ones. |
| UC-08 | I get notified on my phone when something goes down or recovers. |
| UC-09 | I add a new service: it appears automatically (labels) or via a commit to the YAML catalog. |
| UC-10 | I migrate a stack from a VM to the cluster: the application in Portarr stays the same, only its workload changes. |
| UC-11 | A VM stopped without my asking: Portarr flags it and tells me the probable cause (e.g. the hypervisor was out of memory and killed it). |
| UC-12 | I see at a glance whether my hypervisors' RAM, CPU and disk are overloaded, including when the sum of resources allocated to VMs exceeds the physical capacity. |
| UC-13 | I see all my databases, their size, their growth, and how long before they run out of space. |
| UC-14 | For each important database or volume, I know when the last successful backup was taken, where it is stored (e.g. S3), and I am alerted if it is too old or has failed. |
| UC-15 | I receive an email or a notification when something is wrong, and optionally a periodic summary of the fleet's state. |
| UC-16 | I open a service's admin console in one click (e.g. the identity provider's console), not just its user interface. |

---

## 4. Domain model

> 🟡 This section is the backbone of the spec. Among other things, it addresses the principle "VM or cluster, the need is the same".

### 4.1 The entities

```
Environment ──1..n── Runtime ──1..n── Workload
                                         ▲
                                         │ n..n (via selectors)
Stack ──1..n── App ──────────────────────┘
  │             │
  └── Source    └── Check (1..n)
     (IaC repo)
```

| Entity | Definition | Examples |
|---|---|---|
| **Environment** | A physical or logical execution location. Can contain other environments. | `hypervisor-1` (hypervisor), `vm-prod` (VM hosted by `hypervisor-1`), `cluster-a` (Kubernetes cluster), `vps-1` |
| **Runtime** | An execution technology within an environment, exposed by a provider. | `docker@vm-prod`, `kubernetes@cluster-a`, `libvirt@hypervisor-1`, `systemd@vps-1` |
| **Workload** | A running unit. Discovered automatically by providers, never entered by hand. | Container `sonarr`, Deployment `grafana`, Pod `grafana-7f9c…`, VM `vm-prod`, systemd service `trading-worker` |
| **App** | An application in the fleet: name, icon, description, **type** (`web`, `desktop`, `service`), URL(s) if it has any. **Declared** (catalog or labels). Origin: `self-built` (developed by the operator) or `third-party`. | "Sonarr" (web, third-party), "Grafana" (web), "My trading app" (service, self-built), "A home-made Windows client" (desktop, self-built) |
| **Stack** | A coherent group of apps and workloads, deployed together. Also serves as a visual grouping. | "Media", "Monitoring", "Trading" |
| **Source** | The repositories linked to an app or a stack, of two kinds: **code** (the application's code, its dependencies, its releases) and **deployment** (the IaC that deploys it). | Code: `github.com/org/my-app`. Deployment: repo + path + tool (Terraform, Ansible, Helm, Compose) |
| **Version** | The version of an app in three places: **deployed** (what is running), **declared** (what the IaC says), **available** (latest release). | `deployed 1.4.2 · declared 1.4.2 · available 1.5.0` |
| **Check** | A health probe attached to an app, a workload or an environment. | HTTP 200 on `/ping`, open TCP port, Docker healthcheck, Kubernetes readiness |
| **Provider** | A configured connector instance (§7). | "Docker @ vm-prod", "Main Prometheus" |
| **Issue** | A detected problem, aggregated and deduplicated. | "Sonarr down for 12 min", "3 critical CVEs in `jellyfin:10.10`" |
| **Event** | A timestamped fact. | Status change, restart, login, user action |
| **Task / Command** | Work executed by Portarr, scheduled or manual. | Refresh the inventory, scan images, restart a container |

### 4.2 Linking App and Workload (reconciliation)

An App is declared; Workloads are discovered. The link is made through **selectors** 🟡:

```yaml
apps:
  - id: sonarr
    name: Sonarr
    stack: media
    urls:
      - { label: Public, href: "https://sonarr.homelab.example" }
      - { label: LAN, href: "http://10.0.0.10:8989", lanOnly: true }
    workloads:
      - runtime: docker@server-1
        match: { name: sonarr }               # container name
      - runtime: kubernetes@cluster-a
        match: { labels: { app.kubernetes.io/name: sonarr }, namespace: media }
```

Or, from the workload itself (label-based discovery):

```yaml
# docker-compose / Terraform
labels:
  portarr.enable: "true"
  portarr.app: sonarr
  portarr.stack: media
  portarr.url: https://sonarr.homelab.example
  portarr.icon: sonarr
```

A stack declares its members with a **role** 🟡:

```yaml
stacks:
  - id: media
    name: Media
    members:
      - { app: sonarr,      role: critical }   # if Sonarr goes down, the stack no longer works
      - { app: radarr,      role: critical }
      - { app: prowlarr,    role: critical }
      - { app: jellyfin,    role: critical }
      - { app: recyclarr,   role: optional }   # its failure degrades the stack without breaking it
      - { app: flaresolverr, role: optional }
```

**Viability rule**: the stack is `Down` as soon as a `critical` member is `Down` ("Media is not working: Sonarr is down"); it is `Degraded` if an `optional` member is failing. The Overview and notifications talk about the stack **and** name the faulty member.

Rules:
- An app can have **several workloads** (e.g. app + database, or a migration in progress between a VM and the cluster).
- A workload with no associated app is visible in the inventory, but not in the launcher.
- An app with no workload (external service, SaaS site) is a **plain link**, optionally with an HTTP check.

### 4.3 Environment hierarchy

An environment can host another one (hypervisor → VM → Docker runtime). This enables:
- **correlation**: if `hypervisor-1` goes down, the issues of the VMs and apps it hosts are attached to the root cause instead of producing 40 alerts;
- **both points of view on a VM**: the view *from the outside* (hypervisor: powered on, allocated vCPUs, usage as seen by the host) and the view *from the inside* (exporter in the VM: guest OS CPU, RAM, disk). ✅ D-11

### 4.4 The distributed cluster case 🟡

A Kubernetes cluster can have nodes **in different places**:

```
cluster-a (k3s)
├── node cp-1      → hosted by the VM vm-k3s, itself on hypervisor-1
├── node worker-1  → hosted by the same VM, or another one
└── node worker-2  → a VPS at a hosting provider, connected through a tunnel (WireGuard, Tailscale…)
```

Consequences for the model:
- a **node** is both a cluster member (Kubernetes view: Ready, pods, pressure) and a **host** (system view: CPU, RAM, disk, reachability). Portarr links the two, as for VMs (D-11);
- each node indicates **where it is hosted** (VM on a hypervisor, external VPS, physical machine);
- the **network link** between a remote node and the cluster (the tunnel) is a monitored object in its own right (F-HLT-10): if the tunnel goes down, the node becomes NotReady and its pods are evicted, and Portarr must point to the tunnel as the root cause;
- collection from the remote node preferably goes **through the cluster** (exporter DaemonSet, Kubernetes API), which avoids exposing the VPS directly ❓ Q-20.

---

## 5. Status model

🟡 A single vocabulary for all entities:

| Status | Color | Meaning |
|---|---|---|
| `Healthy` | green | All checks pass |
| `Degraded` | orange | Partially working (a non-critical check fails, one replica out of two, high latency) |
| `Down` | red | A critical check fails |
| `Unknown` | gray | No data (provider unreachable, not checked yet) |
| `Maintenance` | blue | Declared maintenance: no alerts |
| `Paused` | light gray | Stopped on purpose (container deliberately stopped, planned VM shutdown) ❓ Q-12 |

**Aggregation** 🟡:
- App = worst status of its **critical** checks; a failing non-critical check yields `Degraded` at most.
- Stack = `Down` if a critical app is `Down`, `Degraded` if at least one app is not `Healthy`.
- Environment = status of its reachability and its resources (full disk → `Degraded`).
- **Anti-flapping**: a status change is only confirmed after N consecutive failures (configurable per check, 2 by default).

---

## 6. Architecture

### 6.1 Overview 🟡

```
 Browser ──HTTPS──► reverse proxy ──► ┌────────────────── Portarr (1 container) ─────────────────┐
                                         │  React frontend (static files)                            │
 API clients ──API key──────────────────►│  Http: REST /api/v1 + OpenAPI · SignalR /hub              │
                                         │  Core: catalog · status · issues · tasks · actions        │
                                         │  Providers (plugins) ────────────────────────────────────┼──► Docker API (socket-proxy)
                                         │  Database: SQLite | PostgreSQL                            │──► Kubernetes API
                                         └───────────────────────────────────────────────────────────┘──► Hypervisor API
                                              │ OIDC                                                ──► Prometheus / Loki
                                              ▼                                                     ──► Trivy · registries
                                         Identity provider                                          ──► ntfy / Telegram / webhook
```

### 6.2 Principles

1. **Pull rather than push**: Portarr polls the APIs at regular intervals, with a cache. No agent of Portarr's own: a machine is connected through the tools it already runs (the Docker API or a socket proxy, node_exporter), see D-117. ✅ Q-20
2. **Data persisted in the database**: configuration, catalog, cached inventory, status and check history, issues, events, audit log, scan cache. **No metrics or logs.**
3. **Real time**: SignalR pushes status changes, events and log streams.
4. **Everything goes through the API**: the UI has no privileged access. Anything the UI does can be scripted.
5. **Degraded mode**: a failing provider puts its entities into `Unknown` without blocking the rest.

### 6.3 Solution components 🟡

| Project | Role |
|---|---|
| `Portarr.Common` | Cross-cutting utilities |
| `Portarr.Core` | Domain, services, provider framework, tasks, statuses |
| `Portarr.Providers.*` | One assembly per provider family (Docker, Kubernetes, Prometheus…) ❓ Q-21 |
| `Portarr.Http` | Authentication, middlewares, SignalR |
| `Portarr.Api.V1` | REST controllers and resources |
| `Portarr.Host` | Entry point, configuration, DI |
| `frontend/` | React application |
| `*.Test` | Unit and integration tests (Testcontainers) |

### 6.4 The ecosystem: what plugs in around Portarr 🟡

Portarr is a **hub**: it collects almost nothing by itself and relies on standard components (D-03, D-17). These components form three circles.

```
                       ┌─────────────────────────── Circle 2: shared backends ────────────────────────────┐
                       │  Prometheus (metrics)     Loki (logs)   Trivy (vulns)     Backup tool              │
                       │  Grafana (exploration)    GitHub (code)  endoflife.date    SMTP / notifications    │
                       └───────▲──────────────────────▲─────────────────────▲──────────────────────────────┘
                               │ remote write / scrape │ push logs            │ API
   Circle 1: collectors ───────┼───────────────────────┼──────────────────────┼─────────────────────────────
   per environment             │                       │                      │
   ┌───────────────┐  ┌────────┴──────┐  ┌─────────────┴──┐  ┌────────────────┴────────────────────────────┐
   │ Docker host   │  │ VM / machine  │  │ Hypervisor     │  │ Kubernetes cluster (all nodes, even remote)   │
   │ socket-proxy  │  │ node_exporter │  │ API (token)    │  │ Read-only ServiceAccount                      │
   │ cAdvisor      │  │ Alloy         │  │ node_exporter  │  │ metrics-server, kube-state-metrics            │
   │ node_exporter │  └───────────────┘  │ Alloy (kernel) │  │ node_exporter + Alloy as a DaemonSet          │
   │ Alloy         │                     └────────────────┘  └───────────────────────────────────────────────┘
   └───────────────┘
                               ▲ Docker API, hypervisor API, Kubernetes API (direct read)
                    ┌──────────┴───────────┐
   Circle 0:        │       PORTARR        │  SQLite/Postgres database · built-in probes (HTTP, TCP, ping, heartbeat)
   the core         │                      │  behind the reverse proxy · OIDC identity (or local accounts)
                    └──────────────────────┘
```

**Collector kit per environment type**

| Environment | To install | What it brings to Portarr |
|---|---|---|
| Docker host | **docker-socket-proxy** (read-only), **cAdvisor**, **node_exporter**, **Grafana Alloy** | Inventory, state, live logs, container and host metrics, historical logs |
| VM or machine without Docker | **node_exporter**, **Alloy** | OS metrics and logs (inside view, D-11) |
| Hypervisor | **API token** (Unraid, Proxmox), **node_exporter**, **Alloy** (kernel logs, to detect the OOM killer) | Outside view of VMs, capacity, shutdown causes |
| Kubernetes cluster | **ServiceAccount** + read-only RBAC, **metrics-server**, **kube-state-metrics**, **node_exporter** and **Alloy** as a DaemonSet | Pods, nodes (including remote ones via tunnel), metrics, logs |

**Operating levels: Portarr stays useful with very little**

| Level | What is connected | Available features |
|---|---|---|
| **0 · Launcher** | Nothing | Apps, links, stacks and environments described by hand (D-32) |
| **0+ · Runtime APIs** | Portarr + socket-proxy and/or Kubernetes API | Launcher, inventory, state, live logs, **real-time** metrics, HTTP/TCP/heartbeat checks, routes, email alerts |
| **1 · + metrics** | + Prometheus and exporters | History, capacity and overcommitment, disk forecasts, sparklines |
| **2 · + logs** | + Loki and Alloy | Log search, **shutdown causes** (OOM), SSH logins |
| **3 · + maintenance** | + Trivy, GitHub, registries, backup tool | Vulnerabilities, dependencies, versions, end of life, backups |

For each unavailable feature, the UI shows **which component to connect** to enable it ("Connect Prometheus to see history"), like System → Health in the *arr apps.

**The kit is not shipped by Portarr** (D-38): each connector's documentation lists what to install and how to connect it. Operators deploy these tools with their own IaC.

**Integrations in the other direction** 🟡:
- **Prometheus discovery**: Portarr exposes an *HTTP service discovery* endpoint (`/api/v1/prometheus/sd`). Prometheus then automatically scrapes everything Portarr knows about, without maintaining the target list by hand (F-API-06).
- **Alertmanager**: Portarr can receive alerts from an existing Alertmanager (webhook) and turn them into issues ❓ Q-57.

---

## 7. Providers and capabilities

### 7.0 v1 reference stack (D-17)

> For each capability, **a single** reference tool in v1, chosen among the most widely used in homelabs and enterprises. The other providers in §7.4 come later, once the reference works.

| Need | v1 reference tool | Status | Why this one |
|---|---|---|---|
| Docker containers | **Docker Engine API** via **docker-socket-proxy** (Tecnativa) | 🟡 | De facto standard; the proxy limits permissions |
| Kubernetes | **Kubernetes API** + **metrics-server** (included in k3s) | 🟡 | Native, no dependencies |
| Hypervisor | **Unraid** (used by the project) then **Proxmox VE** (the most widespread) | ❓ Q-51 | Dogfooding first, then the most common platform |
| Metrics | **Prometheus** + **node_exporter** + **cAdvisor** (+ **kube-state-metrics** in a cluster) | 🟡 | CNCF standard |
| Logs | **Loki** + **Grafana Alloy** (successor to Promtail) | 🟡 | Same ecosystem as Grafana, lightweight |
| Advanced dashboards | **Grafana** (deep links, no heavy integration) | 🟡 | Already indispensable |
| Image and release vulnerabilities | **Trivy** (command line, in a scanner companion, D-131) | 🟡 | The most widely used open-source scanner |
| Code dependencies (vulnerabilities and updates) | **GitHub**: Dependabot + dependency graph | 🟡 | Already enabled on the repositories |
| Image versions | **Registry v2 API** (Docker Hub, GHCR) | 🟡 | OCI standard |
| Runtime end of life | **endoflife.date** | 🟡 | Public reference, free API |
| Identity | Generic **OIDC**, tested with **Keycloak** | 🟡 | Standard |
| Notifications | **Email (SMTP)** | 🟡 | Universal; other channels later |
| Backups | restic through Backrest (hosts, VMs) and K8up (Kubernetes), read-only (D-80, D-81); Q-50 | ✅ | One engine, two front-ends, local array + B2 |
| Reverse proxy (routes) | SWAG/nginx (config files) or Traefik (API) ❓ Q-54 | ❓ | SWAG: used by the project. Traefik: the most widespread, clean API |
| Code dependencies: prerequisites | GitHub token with the *Dependabot alerts: read* permission; *dependency graph* enabled on the repositories | 🟡 | Observed on a real fleet: without it, the API returns 403 / 404 |

### 7.1 Principle

A **provider** is a connector to an external system. As with Sonarr's Indexers, you can configure **zero, one or several of each type**. Each provider type **declares the capabilities** it offers. Features (§9) request a capability, never a specific provider.

This is what answers the question "how do we display the CPU of a VM or a cluster?": the *Metrics* feature requests the `Metrics` capability for an entity, and Portarr resolves which provider supplies it for that entity (§7.3).

### 7.2 Capabilities 🟡

| Capability | What it provides |
|---|---|
| `Inventory` | Discovery of environments and workloads, with their attributes |
| `State` | Current state of a workload (running, exited, restarting, ready 2/3…) |
| `Health` | Result of a probe (HTTP, TCP, native healthcheck) |
| `Logs.Live` | Real-time log stream |
| `Logs.Query` | Search in log history |
| `Metrics` | Time series (CPU, RAM, disk, network) |
| `Actions` | Operations (start, stop, restart, rollout, trigger a job) |
| `Updates` | Available versions for an image, a chart, a package |
| `Vulnerabilities` | Vulnerabilities (CVEs) of an image or a host |
| `AuthEvents` | Logins, failures, sessions |
| `Notify` | Sending notifications |
| `Identity` | Authentication of Portarr users |

### 7.3 Resolving a capability for an entity

For a given entity and capability, Portarr picks the source in this order 🟡:
1. a source **explicitly configured** on the entity (e.g. a custom PromQL query);
2. the **richest** provider that covers the entity (e.g. Prometheus rather than the Docker API for metrics, because it has history);
3. a native **fallback** source (e.g. the Docker `stats` API: real time only, no history).

The UI always shows **where the data comes from** (small "via Prometheus", "via Docker API" badge).

### 7.4 Provider type catalog 🟡

| Provider | Capabilities | Connection | Phase |
|---|---|---|---|
| **Docker** | Inventory, State, Health (native healthcheck), Logs.Live, Metrics (real time, `stats`), Actions | Socket via **docker-socket-proxy** (TCP), or read-only local socket, or TCP + TLS | v0.2 |
| **Kubernetes** | Inventory (nodes, namespaces, deployments, statefulsets, daemonsets, pods), State, Health (readiness/liveness), Logs.Live, Metrics (metrics-server, real time), Actions (rollout restart, scale) | kubeconfig or ServiceAccount (in-cluster) | v0.3 |
| **Prometheus** (and compatibles: VictoriaMetrics, Mimir, Thanos) | Metrics (history), Health (state of `up` targets) | URL + optional auth | v0.4 |
| **Loki** | Logs.Query, Logs.Live (tail), AuthEvents (via LogQL queries) | URL + optional auth | v0.3 |
| **Elasticsearch / OpenSearch** | Logs.Query, AuthEvents, Metrics (if Metricbeat) | URL + API key | ❓ Q-59 |
| **Unraid** | Inventory (VMs, containers, array, disks), State, Metrics (real time), Actions (VM start/stop) | Unraid API (GraphQL) ❓ to be verified | v0.3 |
| **Proxmox VE** | Node and LXC containers: built (D-128); VMs through their own node_exporter (D-59); actions never (D-31) | REST API + token | Built |
| **libvirt** | Inventory (VMs), State, Actions | SSH or libvirt socket | Later |
| **HTTP / TCP / DNS / Ping** (built-in probes) | Health | Directly from Portarr | v0.2 |
| **OCI registries** (Docker Hub, GHCR, private registry) | Updates | Registry v2 API + credentials | v0.5 |
| **Trivy** (scanner companion, D-131) | Vulnerabilities of running images and of the latest release of each repository (SBOM, D-132) | The companion's URL + shared secret (`imageScanner:`) | v0.6 (first slice built in the sandbox, D-131) |
| **CISA KEV and FIRST EPSS** (D-133) | Whether a finding is known to be exploited, and how likely it is to be (enriches the scanner's findings) | Public files, no key (`PORTARR__THREATINTEL__*`) | v0.6 (built in the sandbox, D-133) |
| **Keycloak** | AuthEvents (login events), Identity | Admin API + OIDC client | v0.6 |
| **Generic OIDC** | Identity | Discovery URL, client id/secret | v0.1 |
| ***arr** (Sonarr, Radarr, Prowlarr…) | Health (their own System → Health alerts), widgets (queue) | URL + API key | ❓ Q-31 |
| **Uptime Kuma** | Health (import of existing monitors) | API / metrics | ❓ |
| **Jobs**: webhook, GitHub Actions (`workflow_dispatch`), Semaphore / AWX (Ansible) | Actions (trigger an IaC job) | URL + token | v0.7 |
| **Notifications**: email (SMTP), ntfy, Telegram, Discord, Gotify, webhook | Notify | Depends on the service | v0.3 (email), then the others |
| **GitHub** (and later GitLab, Gitea) | Vulnerabilities (Dependabot alerts, code scanning), Updates (releases, tags), published versions, CI/CD pipeline status, images published to GHCR | Token (fine-grained, read-only) or GitHub App | v0.5 |
| **endoflife.date** | End of life of runtimes, frameworks and OSes (PHP, .NET, Node.js, Python, PostgreSQL, Debian, Kubernetes…) | Public API, no key | v0.5 |
| **Tunnels** (WireGuard, Tailscale, Netbird…) | Health: link state, last handshake, latency | Prometheus metrics from the tunnel tool, or a probe from the cluster ❓ Q-49 | v0.4 |
| **Heartbeat** (built-in probes, *push* mode) | Health: a job (backup, cron) calls a Portarr URL when it finishes; the absence of a call within the expected window triggers an alert | Unique URL per heartbeat | v0.3 |
| **S3 and compatibles** (AWS, MinIO, Backblaze B2, Wasabi…) | Backups: list of objects by prefix, date and size of the latest backup, total volume | Endpoint, bucket, read-only access keys | v0.4 |
| **Databases** (PostgreSQL, MySQL/MariaDB, Redis, MongoDB…) | Inventory (databases), Metrics (size, growth, connections) | Prometheus + exporters preferably; read-only direct connection as a fallback ❓ Q-42 | v0.4 |
| **Backup tools** (restic, Kopia, pgBackRest, Velero…) | Backups: snapshots, status of the last job | API, metrics or reading the repository ❓ Q-41 | Later |

### 7.5 Configuring a provider

As in the *arr apps:
- the form is **generated from the C# class** (`[FieldDefinition]`);
- a **Test** button before saving;
- secrets are **encrypted in the database** and never returned in clear text by the API;
- each provider has its own **health status**, visible in System → Health ("Prometheus provider unreachable for 5 min").

---

## 8. Navigation and screens

### 8.1 Menu structure (inspired by the *arr apps) 🟡

| Menu | *arr equivalent | Sub-pages | Content |
|---|---|---|---|
| **Overview** | — (Portarr-specific) | — | Home page 🟡 ❓ Q-43: global view of the fleet, at several levels (E-00) |
| **Apps** | Series / Movies | All · by Stack · Favorites | The launcher: application tiles, with their status |
| **Infrastructure** | — (Portarr-specific) | Environments · Workloads · Capacity · Map | Technical inventory: hosts, VMs, clusters, containers, pods; capacity |
| **Data** | — (Portarr-specific) | Databases · Storage · Backups | Databases, disk space, backups (D-12) |
| **Activity** | Activity | Queue · History | Running tasks and actions, then the event history |
| **Issues** | Wanted | Active · Snoozed · Resolved | Everything that is wrong, prioritized |
| **Maintenance** | Calendar | Versions · Updates · End of life · Deployments · Ignored | Deployed / declared / available versions, updates, end of life, deployment history 🟡 (formerly "Updates", broadened by D-14) |
| **MCP** | — (Portarr-specific) | Servers · Workstations | The operator's MCP servers: health, how to install each one per assistant, which workstation wants what (D-110 to D-116) |
| **Security** | — | Vulnerabilities · Logins | Vulnerabilities (images **and** code dependencies) and logins |
| **Settings** | Settings | General · Catalog · Providers · Checks · Notifications · Users & Auth · UI | Configuration |
| **System** | System | Status · Health · Tasks · Backup · Updates · Events · Logs | Health and maintenance of Portarr itself |

Persistent header: global search (Ctrl+K), global health indicator, issue counter, user menu.

### 8.2 Main screens (description for mockups) 🟡

**E-00 · Overview (proposed home page)**
- Goal: in 5 seconds, know whether everything is fine and, if not, *where* and *at what level*.
- **Verdict banner**: "All good" or "2 critical problems, 3 warnings", with a link to Issues.
- **Layered view**, from top to bottom, each level with its counters (✓ / ⚠ / ✗):
  1. **Hypervisors and clusters**: CPU, RAM and disk pressure (gauges), allocated vs physical RAM.
  2. **VMs and nodes**: powered on / expected, recent unexpected shutdowns.
  3. **Workloads**: running / failing / crash-looping.
  4. **Apps and stacks**: aggregated status per stack ("Media: 9/10").
  5. **Data**: databases (space left), oldest latest backup, failed backups.
- **Recent events feed**: shutdowns, restarts, recoveries, alerts sent.
- **Quick access**: favorite apps (compact launcher) and Ctrl+K search.

**E-01 · Apps (the launcher)**
- Summary banner: "42 apps · 40 ✓ · 1 ⚠ · 1 ✗", active issues, last refresh.
- Tiles grouped by stack, in collapsible sections or in tabs ❓ Q-05. Each tile: icon, name, status indicator, short description, quick actions on hover (open, logs, details).
- *arr view modes: **Posters** (tiles), **Table** (dense list), **Overview** (tile + mini-metrics).
- *arr toolbar: filter (status, stack, environment, tag), sort, view options.

**E-02 · App detail**
- Header: icon, name, status, URLs, stack, tags, link to the IaC source.
- Tabs: **Overview** (checks and their history, associated workloads with their environment, CPU/RAM mini-charts) · **Logs** (live, merged workloads) · **Metrics** · **Updates** · **Security** · **Events**.
- Actions: restart, maintenance, edit (if the app comes from the UI).

**E-03 · Infrastructure → Environments**
- Tree or cards: hypervisor → VM → runtimes; cluster → nodes.
- Per environment: status, CPU/RAM/disk (gauges + sparkline), number of workloads, uptime.

**E-04 · Infrastructure → Machines** (D-54, replaces the former Workloads table)
- Unraid-style dashboard: one card per machine (Docker host, Kubernetes node) with a live CPU chart (10 min, in memory, refreshed every 2 s), load bar, memory ring and the top running consumers as bars, side by side; a hypervisor followed by its VMs, with their allocation and guest load (D-59). No status table.
- With a node_exporter (D-72 to D-74): host values every second, pushed over SSE: load and I/O wait, per-core bars, load average, CPU temperature, memory ring that sums to the total, swap bar.
- Workload detail (reached from a consumer or an app): inspect (ports, volumes, masked environment variables, labels), logs, metrics, actions.

**E-05 · Issues**
- Prioritized list: severity, entity, description, since when, source. Actions: open the entity, snooze, acknowledge.
- Grouping by root cause ("hypervisor-1 unreachable → 12 related issues").

**E-06 · Maintenance** (first slice: [verticals/V4-maintenance.md](verticals/V4-maintenance.md), D-64 to D-67)
- **Versions**: one row per app: deployed version · declared in the IaC · latest available, with a gap indicator (up to date, behind by patch/minor/major, **drift** if deployed ≠ declared). Self-built / third-party filter.
- **Updates**: app/workload, current version → available, type (patch/minor/major), date, release notes, IaC source to change.
- **End of life**: runtimes and frameworks at or near end of life ("PHP 5.6: out of support since 2018", ".NET 6: out of support"), per app.
- **Deployments**: chronological feed of detected version changes ("app-x 1.4.2 → 1.5.0, 2 h ago, via CI pipeline").
- Timeline view (Calendar-style) of new versions and end-of-life deadlines.

**E-07 · Security**
- Vulnerabilities: per image, Critical/High/Medium/Low counters, CVE details with or without an available fix.
- Logins: login feed (SSH, SSO), failures highlighted, source IP, geolocation ❓.

**E-08 · Logs (full-screen view)**
- Live stream, pause/resume, search, level filter, multi-selection of workloads (a stack's logs merged and color-coded), timestamps, download.

**E-09 · Settings → Providers**
- Grid of cards by type, "+" button, modal generated from `[FieldDefinition]`, Test button. Identical to the *arr Indexers.

**E-10 · System → Status / Health / Tasks**
- Taken from the *arr apps: version, uptime, database; internal checks; scheduled tasks with interval, last and next run, "run now" button.

### 8.3 Usability 🟡

- Dark theme by default, light theme available (like the *arr apps).
- Responsive: usable on a phone, at least Apps, Issues and app detail ❓ Q-06.
- Keyboard shortcuts: Ctrl+K (search), `g a` (Apps), `g i` (Issues)…
- **Icons**: each app has **its real icon**, resolved automatically from a community set (*dashboard-icons*) based on the image or the name, and editable (pick from the set or upload). Fallback: a letter on a colored background.
- **Art direction** (feedback on the v1 mockups, deemed too "Bootstrap"): a bold, playful, "cartoon" visual identity. Thick cards with very rounded corners and a strong drop shadow, rounded fonts (Fredoka-style headings), vivid colors on a midnight-blue background, a pirate wink (*arr* → "Ahoy", porthole logo). Resource visualizations must be at least as rich as those of a hypervisor UI (CPU per core, memory broken down by consumer, disks). To be validated on the v2 mockups.

---

## 9. Feature catalog

> Format of each feature: **Need** → **Display** → **Sources** (per environment type) → **Rules** → **Phase** → **Questions**.
> The "Sources" table answers "how do we obtain and display this data depending on whether it is a host, a VM, a container or a cluster".

### 9.1 F-CAT — Catalog and launcher

**F-CAT-01 · Application tiles** 🟡
- **Need**: access any app in one click.
- **Display**: E-01. Click = open the main URL (same tab or new tab, configurable).
- **Rules**: several URLs per app (Public, LAN, Admin…); default URL chosen according to the address Portarr is opened on (D-46).
- **Phase**: v0.1

**F-CAT-02 · Grouping by stack, groups and tags** 🟡
- **Need**: organize apps by theme (Media, Monitoring, Trading…).
- **Rules**: an app belongs to **one stack** (primary grouping) and has **0..n tags** (cross-cutting grouping: "admin", "family"). ❓ Q-05: stacks = tabs, sections, or pages?
- **Phase**: v0.1

**F-CAT-03 · Global search (Ctrl+K)** 🟡
- **Need**: find and open an app, a workload or a page without a mouse.
- **Display**: command palette; typed results (App, Workload, Environment, Action, Page).
- **Phase**: v0.1

**F-CAT-04 · Catalog sources** 🟡
- **Need**: declare apps in the most DevOps way possible.
- **Sources**:

| Source | Mechanism | Phase |
|---|---|---|
| YAML file | `catalog.yaml` mounted into the container, hot-reloaded, published JSON schema | v0.1 |
| Labels | `portarr.*` on Docker containers and Kubernetes objects | v0.2 |
| UI | Creating and editing apps and stacks from the UI (wizard for novices: pick a discovered workload, Portarr pre-fills name, icon, URL from the reverse proxy, check) | v0.2 (D-19) |
| Terraform | `portarr` Terraform provider (resources `portarr_app`, `portarr_stack`, `portarr_check`) that calls the API | v0.5 (F-API-05) |
| Git repository | Portarr clones a repo and reads the catalog (GitOps) | Later |
| IaC import | Ansible inventory, Terraform state | Later |

- **Rules**: in case of conflict, the priority order is to be defined ❓ Q-09. Each app shows its origin ("from catalog.yaml", "from labels", "created in the UI", "Terraform"). An app managed through configuration is **read-only** in the UI, so that a manual change is not overwritten by the next `apply`.

**F-CAT-05 · Favorites, ordering, customization** 🟡
- Pin apps, reorder (drag and drop), hide. Per user or global ❓ Q-03.
- **Phase**: v0.2

**F-CAT-06 · External links and bookmarks** 🟡
- Apps without a workload (external sites, documentation, cloud consoles) with an optional HTTP check.
- **Phase**: v0.1

**F-CAT-07 · Application types and non-launchable apps** 🟡 (D-15)
- **Need**: reference *all* the applications in the fleet, including those that cannot be opened in a browser.

| Type | In the launcher | What Portarr tracks |
|---|---|---|
| `web` | Clickable tile (main URL + secondary URLs: Admin, API, docs) | Health, workloads, metrics, versions, vulnerabilities, dependencies |
| `desktop` (thick client, Windows/macOS/Linux app, mobile) | Non-clickable tile, "Desktop" badge; links to the repository, the releases, the download page ❓ Q-47 | Dependencies (Dependabot), framework end of life, published versions vs installed version ❓ |
| `service` (bot, worker, headless API, job) | Absent from the launcher by default, visible in Apps → All | Health (heartbeat, workload), metrics, versions, vulnerabilities |

- **Rule**: technical backends (databases, caches, brokers) are **not** apps; they are workloads attached to the app they serve, and databases (F-DAT).
- **Phase**: v0.1 (types), v0.5 (dependency tracking)

### 9.2 F-HLT — Health

**F-HLT-01 · HTTP(S) check** 🟡
- **Need**: know whether an app responds.
- **Parameters**: URL, method, expected status codes, expected content (keyword or regex), timeout, interval, headers, TLS verification on/off, critical or not.
- **Display**: indicator on the tile; in the detail view, bar history (last 90 checks, Uptime Kuma-style), latency, uptime over 24 h / 7 d / 30 d.
- **Phase**: v0.2

**F-HLT-02 · TCP, DNS, ICMP checks** 🟡
- Open port, DNS resolution, ping (for hosts and network devices).
- **Phase**: v0.2

**F-HLT-03 · Native workload state** 🟡

| Type | Source | What we display |
|---|---|---|
| Docker container | `inspect`: `State.Status`, `State.Health.Status` (if `HEALTHCHECK` is defined), `RestartCount` | running / exited / restarting; healthy / unhealthy / starting; recent restarts |
| Kubernetes Deployment / StatefulSet | `status.readyReplicas` / `spec.replicas`, conditions | 2/3 ready → `Degraded`; 0/3 → `Down` |
| Kubernetes Pod | phase, `Ready` conditions, `restartCount`, reasons (`CrashLoopBackOff`, `OOMKilled`, `ImagePullBackOff`) | Readable state and reason |
| VM (Unraid, Proxmox, libvirt) | power state via the hypervisor API | running / stopped / paused |
| systemd service | `systemctl is-active` (via SSH or exporter) ❓ Q-22 | active / failed |

- **Rules**: a native `unhealthy` healthcheck is equivalent to a failing critical check.
- **Phase**: v0.2 (Docker), v0.3 (Kubernetes, VM)

**F-HLT-04 · Health of hosts and environments** 🟡

| Type | Source |
|---|---|
| Host / VM (inside view) | Prometheus `up{job="node"}` + thresholds on disk, RAM and load, or ping/TCP as a fallback |
| VM (hypervisor view) | Hypervisor API |
| Kubernetes cluster | API server reachability, `Ready` nodes, failing system pods |
| Hypervisor | Hypervisor API (array, disks, temperatures if available) |

- **Phase**: v0.2

**F-HLT-08 · Heartbeats (push-mode checks)** 🟡
- **Need**: monitor things that *do not answer requests*: backup jobs, cron, scripts, ETL. The "dead man's switch" principle (healthchecks.io-style).
- **Mechanism**: Portarr generates one URL per heartbeat. The job calls it on each run (`/start`, `/success`, `/fail`, with an optional log excerpt). No call within the period + grace delay → `Down`.
- **Display**: list of heartbeats, last run, duration, bar history; can be attached to an app, a stack or a database (F-BAK).
- **Phase**: v0.3

**F-HLT-09 · Unexpected shutdowns and probable cause** 🟡
- **Need**: no longer put up with VMs or containers that "go down at random" without explanation (UC-11).
- **Detection**: a workload goes from running to stopped/exited **without any action** recorded in Portarr and without declared maintenance → "unexpected shutdown" event.
- **Root-cause search**, cross-referencing the data available around the time of the shutdown:

| Clue | Source |
|---|---|
| Host OOM killer (`Out of memory: Killed process … qemu`) | Hypervisor kernel logs via Loki, or hypervisor API |
| Container `OOMKilled` / exit code 137 | Docker `inspect`, Kubernetes pod status |
| Host RAM close to 100% just before | Host metrics (Prometheus) |
| Host reboot | Host uptime |
| Full disk | Disk metrics |

- **Display**: in the event and the issue, "Probable cause: out of memory on hypervisor-1 (RAM at 98% at 03:12, OOM killer killed vm-app-2)", with the chart for the period.
- **Phase**: v0.4

**F-HLT-11 · Automatically suggested checks** 🟡
- **Observation on a real fleet**: the vast majority of containers have **no** Docker `HEALTHCHECK`. Their "running" state does not tell whether they respond.
- **Mechanism**: when an app is onboarded, Portarr suggests a default check: HTTP on the URL taken from the reverse proxy (F-NET-01), or on the exposed port, or a heartbeat for a job. The operator approves it in one click.
- **Display**: an "unmonitored" indicator on apps without a real check; a counter in the Overview ("12 apps without a check").
- **Phase**: v0.2

**F-HLT-10 · Network links and tunnels** 🟡
- **Need**: monitor the links the fleet depends on, in particular the tunnel connecting a remote node (VPS) to the cluster (§4.4).
- **Sources**: tunnel tool metrics (last WireGuard handshake, Tailscale peer state), ping/TCP from the cluster, node `Ready` state.
- **Display**: in Infrastructure → Map, the links between environments with their state and latency; issue "tunnel to worker-2 down for 4 min → node NotReady, 6 pods rescheduled".
- **Phase**: v0.4

**F-HLT-05 · Correlation and root cause** 🟡
- If a parent environment is `Down`, its children switch to `Unknown (parent down)` and do not generate separate issues.
- **Phase**: v0.3

**F-HLT-06 · Maintenance** 🟡
- Declare a maintenance window (immediate or scheduled) on an app, a stack or an environment: `Maintenance` status, alerts muted.
- **Phase**: v0.3

**F-HLT-07 · TLS certificates** 🟡
- Expiry date of the certificates of public URLs; issue 14 days before expiry (configurable threshold).
- **Phase**: v0.2

### 9.3 F-INV — Inventory

**F-INV-01 · Environment list** 🟡
- Tree hypervisor → VM → runtime; cluster → nodes. Status, resources, number of workloads. (E-03)
- **Phase**: v0.2

**F-INV-02 · Workload list** 🟡
- Table filterable by environment, type, status, stack, linked app or not. (E-04)
- **Phase**: v0.2

**F-INV-03 · Workload detail** 🟡

| Type | Information |
|---|---|
| Container | image and digest, command, ports, volumes, networks, environment variables (**values masked** by default), labels, restart policy, creation date |
| Pod / Deployment | namespace, containers, images, requests/limits, node, recent Kubernetes events, owner |
| VM | vCPUs, allocated RAM, disks, network, OS ❓ |

- **Phase**: v0.2

**F-INV-04 · Orphan workloads** 🟡
- Highlight workloads that run without an associated app, or that do not come from any known IaC source ("drift").
- **Phase**: v0.5 ❓ Q-27

**F-INV-06 · Inferred origin and dependencies** 🟡
- **Observation on a real fleet**: a container's origin can almost always be read from its labels, and its dependencies from its configuration.
- **Origin**: `com.docker.compose.project` / `working_dir` (Compose), `managed-by=terraform` + `project=<repo>` (Terraform, convention to be documented), `net.unraid.docker.managed` (Unraid), Helm labels and `app.kubernetes.io/*` (Kubernetes). No trace = "started by hand", flagged as such.
- **Dependencies**: a workload that references another workload's name in its configuration (environment variables, without ever reading or displaying secret values), or that shares a dedicated network with it, is suggested as a **dependency**. Portarr uses this to suggest stack members and to draw the map (Infrastructure → Map).
- **Signal**: a database that no workload references is flagged ("database with no known consumer").
- **Phase**: v0.2

**F-INV-05 · Abandoned workloads** 🟡
- **Observation on a real fleet**: dozens of containers have been stopped for months, even years, cluttering the views and the disk.
- **Mechanism**: list of workloads stopped for more than N days (30 by default), with their size (image + volumes) and the reclaimable space. They can be marked "archived" to remove them from the views. No deletion by Portarr (D-16).
- **Phase**: v0.3

### 9.4 F-LOG — Logs

**F-LOG-01 · Live logs** 🟡
- **Need**: see a container's or a pod's logs in real time, like `docker logs -f`.

| Type | Source |
|---|---|
| Docker container | Docker API `GET /containers/{id}/logs?follow=true` via socket-proxy |
| Kubernetes Pod | Kubernetes API `pods/log?follow=true` (container selection if there are several) |
| Host / VM / systemd service | Loki (`journal`, `/var/log/*`), if collected |
| Fallback | Loki for any workload whose logs are shipped there |

- **Display**: E-08, or the Logs tab. Browser transport via SignalR. The last 500 lines, then the stream ❓ Q-16.
- **Phase**: v0.3

**F-LOG-02 · Merged logs of a stack** 🟡
- Select several workloads (or an entire stack): merged stream, one color per source.
- **Phase**: v0.3

**F-LOG-03 · Historical search** 🟡
- Via Loki: time range, text, level. "Open in Grafana Explore" link with the query pre-filled.
- **Phase**: v0.4

### 9.5 F-MET — Metrics

**F-MET-01 · Normalized metrics** 🟡
- **Need**: see the CPU, RAM, disk and network of any entity, with the same chart regardless of its type.
- **Principle**: Portarr defines **canonical metrics** (`cpu.usage`, `memory.used`, `memory.limit`, `disk.used`, `disk.size`, `net.rx`, `net.tx`, `restarts`). Each provider knows how to translate them for each entity type.

| Entity | Preferred source (history) | Typical query | Fallback (real time only) |
|---|---|---|---|
| Physical host or VM (inside view) | Prometheus + node_exporter | `1 - avg(rate(node_cpu_seconds_total{mode="idle",instance=~"$host.*"}[5m]))` | — |
| VM (hypervisor view) | Hypervisor API, or Prometheus + libvirt/Proxmox exporter | `rate(libvirt_domain_info_cpu_time_seconds_total{domain="$vm"}[5m])` | Hypervisor API |
| Docker container | Prometheus + cAdvisor | `rate(container_cpu_usage_seconds_total{name="$container"}[5m])` | Docker `stats` API |
| Kubernetes Pod | Prometheus + cAdvisor (kubelet) | `sum by (pod) (rate(container_cpu_usage_seconds_total{namespace="$ns",pod="$pod"}[5m]))` | metrics-server (`metrics.k8s.io`) |
| Kubernetes node | Prometheus + node_exporter | same as host | metrics-server |
| Kubernetes cluster (aggregated) | Prometheus | sum of the nodes; *usage* vs *requests* vs *allocatable* | metrics-server (sum) |
| Stack / App | Sum of the linked workloads | — | — |

- **Rules**:
  - queries are **overridable templates** per provider (label names vary from one installation to another);
  - CPU is expressed in **cores** and as a **% of capacity** (of the host, of the container limit, or of the cluster's allocatable) ❓ Q-15;
  - the source is always shown (§7.3).
- **Display**: sparklines on tiles (Overview mode) and lists; charts with 1 h / 6 h / 24 h / 7 d ranges in detail views; gauges for the current snapshot; "open in Grafana" button.
- **Phase**: v0.4 (Prometheus), v0.2 (real time via Docker `stats`)

**F-MET-02 · Capacity and overcommitment view** 🟡
- **Need**: understand whether the infrastructure is properly sized and anticipate saturation (UC-12). Promoted to a major feature after observing VMs killed for lack of RAM.
- **Display** (Infrastructure → Capacity): per hypervisor or cluster, three stacked bars per resource: **physical**, **allocated** (sum of the VMs' RAM and vCPUs, or of the requests in the cluster), **actually used**. Visual alert when allocated exceeds physical (overcommitment), and when usage approaches physical.
- **Sources**: hypervisor API (VM allocation), Prometheus (host usage), Kubernetes API (requests/limits, allocatable).
- **Rules**: configurable thresholds; a `Warning` issue if the host's used RAM stays above 90% for 10 min (default values).
- **Phase**: v0.4

**F-MET-05 · "Who uses what" resource explorer** 🟡
- **Need** (mockup feedback): for a given environment (e.g. a VM with 4 vCPUs and 12 GB hosting a k3s cluster), see **which containers or pods use how much**, in a very visual and interactive way, with direct access to logs.
- **Display**: a **proportional map** (treemap) of the environment's capacity, split by stack or namespace then by workload, plus "system" and "free". Memory / CPU toggle. Clicking a workload opens a panel: usage versus limit, chart, restarts, node, **latest logs**, "live logs" and "open in Grafana" buttons. Below the map, a stacked area chart of CPU per namespace over time, with the environment's limit and deployment markers.
- **Navigation**: breadcrumb hypervisor → VM → namespace → pod. The same screen serves a Docker host (split by compose stack).
- **Phase**: v0.4

**F-MET-04 · Trends and forecasting** 🟡
- For disk (hosts, volumes, databases): linear projection of growth, "full in ~23 days". Issue if the deadline is below a threshold.
- **Phase**: v0.5

**F-MET-03 · Custom metrics** 🟡
- Add app-specific indicators to an app through a PromQL query (e.g. "orders executed / h" for a trading app), displayed as a widget.
- **Phase**: later ❓ Q-30

### 9.6 F-UPD — Updates

**F-UPD-01 · Detecting outdated images** 🟡
- **Need**: know which images have a new version.

| Case | Method |
|---|---|
| Versioned tag (`10.9.1`) | List the registry tags, compare using semver; classify as patch / minor / major |
| Floating tag (`latest`, `release`) | Compare the local **digest** with the remote digest of the same tag |
| Kubernetes image | Same, from the pod specs |
| Helm chart | Compare with the chart repository ❓ later |
| Host OS packages | ❓ Q-26 (out of scope?) |

- **Rules**: tag filters per app (regex, e.g. ignore `-beta`); ignore a version; limited check frequency (respecting Docker Hub quotas).
- **Display**: E-06; "update" badge on the tile; link to the release notes (GitHub releases, if the source repository is known).
- **Phase**: v0.5

**F-UPD-02 · Link to the IaC source** 🟡
- For each update, indicate **where to change it**: repo, file, variable (e.g. `terraform/media/variables.tf → sonarr_image_tag`). Portarr **does not open** a PR and changes nothing (D-16).
- **Phase**: v0.5

**F-UPD-04 · Version inventory** 🟡 (D-14)
- **Need**: have an overview of each app's version, whether you manage it yourself (CI/CD with automatic versioning) or not.

| Version | Source |
|---|---|
| **Deployed** | Tag or digest of the running image; OCI label `org.opencontainers.image.version`; the app's version endpoint if declared (e.g. `/api/version`); for a VM or a host, the OS version |
| **Declared** | Value read from the deployment repository (Terraform variable, Helm value, Compose file) ❓ Q-27 |
| **Available** | Releases and tags of the code repository (GitHub), registry tags |

- **Rules**: deployed ≠ declared = **drift** (the deployment was not applied, or a manual change was made); deployed < available = update possible (F-UPD-01).
- **Phase**: v0.5

**F-UPD-05 · Deployment detection** 🟡
- **Need**: be aware when a version changes, even if it was changed by a GitOps pipeline or an automated tool rather than by yourself.
- **Mechanism**: comparison of the deployed version between two inventories → "Deployment" event (before → after, time, workload). If a CI/CD pipeline notifies Portarr (webhook), the event is enriched (commit, author, link to the run).
- **Display**: Maintenance → Deployments, Activity feed, vertical marker on metric charts ("deployment here") to see the effect of a new version.
- **Notification**: "On Deployment" trigger (F-NOT-02).
- **Phase**: v0.5

**F-UPD-06 · End of life of runtimes and frameworks** 🟡
- **Need**: be warned that an app relies on an obsolete runtime ("this container runs on PHP 5, move to PHP 8").
- Runtime **detection**: base image (`php:5.6-apache`), packages detected by the scanner (Trivy lists OSes and runtimes), code repository files (`*.csproj` → `TargetFramework`, `package.json` → `engines`, `composer.json`), or declaration in the catalog.
- **Reference data**: endoflife.date.
- **Built first for machines (D-118, D-119)**: the operating system of each machine and the K3s lines of a cluster, with their support dates and newer versions, in the Maintenance page's Platforms tab. The runtimes of apps (base images, files of repositories) stay to do.
- **Display**: Maintenance → End of life; badge on the app tile; `Warning` issue as end of life approaches, `Critical` once it has passed (configurable thresholds).
- **Phase**: v0.5

**F-UPD-07 · Code dependency evolution** 🟡 (D-14)
- **Need**: a **developer view** of one's applications (web and desktop alike). Know that a library in use has released a new version, and judge whether it is worth evolving the application. This is **not** a need for usage statistics.
- **Example**: a WinUI desktop app uses a video playback library (NuGet package). A new major version comes out: Portarr displays it with a link to its release notes.
- **Sources** 🟡:

| Step | Source |
|---|---|
| List of a repository's dependencies | GitHub dependency graph (repository SBOM export) |
| Latest version of each dependency | Package registries (NuGet, npm, PyPI…) or an aggregator such as deps.dev ❓ to be validated |
| Release notes | GitHub releases of the dependency's project, if known |

- **Display**: in the app detail, **Dependencies** tab: package, version in use, latest version, gap (patch/minor/major), age, link to the release notes. Ability to **follow** some key dependencies ("notify me when this library releases a version") and ignore the others.
- **Rules**: no issue for a mere update (it is information); an issue only if there is a vulnerability (F-SEC-04) or an end of life (F-UPD-06).
- **Phase**: v0.5

**F-UPD-03 · Updates of Portarr itself** 🟡
- Like the *arr apps: System → Updates, list of versions and changelog. No automatic in-container update (you change the image tag).
- **Phase**: v0.5

### 9.7 F-SEC — Security

**F-SEC-01 · Image vulnerabilities** 🟡
- **Source**: Trivy, run by the scanner companion (Portarr sends it the image references, D-131, and the repositories whose latest release to read, D-132; first slice: the Maintenance page and the MCP, not yet Security → Vulnerabilities).
- **Display**: E-07; counters by severity on an app's detail view; issue if a Critical CVE has an available fix, or if a finding is known to be exploited in the wild (CISA KEV, fix or no fix, D-133); findings ordered known exploited first, then by severity, then by likelihood of exploitation (EPSS).
- **Rules**: each image or release is scanned at most once a day (the first time it is named, then daily), by the scanner companion; its results stay in the scanner's `results.json` and in Portarr's memory (nothing in Portarr's database); ignoring a CVE with a justification is not built yet.
- **Phase**: v0.6

**F-SEC-02 · Logins and authentication failures** 🟡

| Source | Data |
|---|---|
| Host SSH | Loki (`sshd` / `auth.log` / journal logs): successes, failures, IP, user |
| Identity provider | Keycloak: events API (LOGIN, LOGIN_ERROR) |
| Portarr itself | Its own audit log |
| Third-party apps | ❓ |

- **Display**: chronological feed, failures highlighted, grouping by IP, issue on a burst of failures (configurable threshold).
- **Phase**: v0.6

**F-SEC-04 · Vulnerabilities in code dependencies** 🟡 (D-14)
- **Need**: be notified when a dependency of one of your applications has a vulnerability (e.g. a Dependabot alert), for web apps and thick clients alike.
- **Sources**: Dependabot and code scanning alerts from the GitHub repository linked to the app; later GitLab and Gitea; as a fallback, a Trivy scan of the repository (`trivy repo`) ❓.
- **Display**: a highly visible **⚠ "vulnerability detected" badge** on the app tile and in the Overview: this is the main expectation. The details are in Security → Vulnerabilities, with an **origin** column (container image / code dependency), the severity, the package, the fixed version and a link to the Dependabot alert. The operator then acts on their own (D-16).
- **Rules**: a critical vulnerability with a fix available for more than N days → issue; alerts closed on GitHub are closed in Portarr.
- **Phase**: v0.5

**F-SEC-03 · Exposure** 🟡
- List what is exposed: ports published on hosts, public URLs, apps without authentication in front of them ❓ Q-29.
- **Phase**: later

### 9.8 F-ISS — Issues

**F-ISS-01 · Problem aggregation** 🟡
- **Sources**: failing checks, failing workloads, resources above a threshold (disk > 90%), certificates close to expiry, critical CVEs, unreachable providers, overdue major updates ❓.
- **Rules**: deduplication (one issue per cause, not per check), `Critical / Warning / Info` severities, attachment to the root cause (F-HLT-05), automatic resolution when the condition disappears.
- **Actions**: acknowledge, snooze (duration), open the entity.
- **Phase**: v0.3

### 9.9 F-ACT — Activity and actions

**F-ACT-01 · Workload actions** ❌ Out of scope (D-31)

| Type | Actions |
|---|---|
| Container | start, stop, restart, pull + recreate ❓ |
| Deployment / StatefulSet | rollout restart, scale |
| Pod | delete (recreated by its controller) |
| VM | start, shutdown, force stop, reboot |
| Stack | restart all its workloads, in order ❓ |

- Kept for the record only: Portarr never acts on workloads (D-31). The operator uses their own tools.

**F-ACT-02 · Triggering IaC jobs** ❌ Out of scope (D-31)
- Declare **jobs** (webhook, GitHub Actions `workflow_dispatch`, Semaphore/AWX template…) attached to a stack: "redeploy Media", "terraform plan monitoring".
- **Display**: button on the stack; tracking in Activity → Queue; link to the job logs.
- **Phase**: v0.7

**F-ACT-03 · Activity** 🟡
- **Queue**: running tasks and actions, with progress. **History**: all events, filterable.
- **Phase**: v0.3

### 9.10 F-NOT — Notifications

**F-NOT-01 · Channels** 🟡
- `Notify` providers (§7.4), configured like the *arr *Connections*, with a Test button.
- **Built (D-129, [ADR 0022](adr/0022-portarr-writes-to-the-operator-through-the-shared-notification-package-in-categories.md))**: one channel, mail (HTML and plain text) through the shared `MafLabs.Notifications` package, to one configured recipient, in four categories (apps, infrastructure, data, maintenance) with a template each, and a Test button (`POST /api/v1/notifications/test`, HTML too). The channel is the package's `INotificationProvider`, not a Portarr `Notify` provider: another channel is one class in the package. The connection is a deployment setting (`PORTARR__NOTIFICATIONS__SMTP__*`, the password in a file).
- **Phase**: first slice built (D-129); the other channels v0.7. Q-17 is resolved: e-mail from v0.3.

**F-NOT-02 · Rules** 🟡
- Triggers to tick per channel, as in the *arr apps: On Down · On Recovery · On Degraded · On Unexpected Stop · On Deployment · On Update Available · On End Of Life · On Critical CVE · On Backup Missed · On Login Failure Burst · On Action.
- Filters by stack, tag and severity; delay before notification.
- **Built (D-129)**: not per-channel triggers but **per-category settings** over `IAttentionService`: for each of apps, infrastructure, data and maintenance the operator ticks whether it writes, from which level (info, warning, danger: a filter by severity), how often it reminds, how many reminders and how many mails a day, plus an overall daily cap. By default an app down, an environment unreachable or a machine not ready (danger) and a backup that failed, is missing or is late (warning and above) are mailed once per category when the category has had them for five minutes; maintenance is off. Not built: the other triggers (recovery, deployment, login failures…), per-stack filters, the quota of a service (the next vertical).
- **Phase**: v0.3 (email), v0.7 (advanced rules)

**F-NOT-04 · In-app and browser notifications** 🟡
- Real-time toasts in Portarr (SignalR) when an app or a VM goes down or recovers, and **browser push** notifications (Web Push, Portarr installable as a PWA) even with the tab closed.
- **Not built** (D-129 built the mail only): when it is, it reuses the categories and their minimum level, so that a category set to `danger` toasts the same findings it mails; the level and category already travel with each notification for a channel that is not mail.
- **Phase**: v0.3

**F-NOT-03 · Periodic summary** 🟡
- A summary email (or message): what went down and recovered, open issues, pending updates, overdue backups, disk space. Frequency ❓ Q-44.
- **Not built.** The maintenance category (off by default because its findings are noisy, D-129) is the natural first content of a digest: a weekly list rather than a mail per finding.
- **Phase**: v0.4

### 9.11 F-SYS — System (Portarr itself)

| ID | Feature | Phase |
|---|---|---|
| F-SYS-01 | **Status**: version, uptime, database, .NET runtime, paths | v0.1 |
| F-SYS-02 | **Health**: internal health (unreachable providers, database, disk space, invalid configuration) | v0.2 |
| F-SYS-03 | **Tasks**: scheduled tasks (refresh inventory, checks, scans, update check, housekeeping), intervals, manual run | v0.2 |
| F-SYS-04 | **Backup / Restore**: scheduled backups of the database and configuration, restore from the UI | v0.3 |
| F-SYS-05 | Portarr **logs**, level adjustable at runtime | v0.1 |
| F-SYS-06 | **Portarr metrics**: Prometheus `/metrics` endpoint, OpenTelemetry traces | v0.2 |

### 9.12 F-SET — Settings

| ID | Feature | Phase |
|---|---|---|
| F-SET-01 | **General**: display name, logo, base URL, API key, time zone | v0.1 |
| F-SET-02 | **Providers** (E-09) | v0.2 |
| F-SET-03 | **Catalog**: sources, editing ❓ Q-08 | v0.1 |
| F-SET-04 | **Checks**: default values (interval, timeout, anti-flapping) | v0.2 |
| F-SET-05 | **Users & Auth**: local accounts, roles, API keys, activity (V7, D-92 to D-98; ✅ step 1); OIDC (D-99, planned step 2) | v0.1 |
| F-SET-06 | **UI**: theme, language, date format, default view mode | v0.1 |
| F-SET-07 | **First-run wizard**: create the admin (✅ V7: setup screen, or `PORTARR__AUTH__ADMINUSER` + `ADMINPASSWORDFILE`), add a first provider, import a catalog | v0.2 |

### 9.13 F-API — API and integrations

| ID | Feature | Phase |
|---|---|---|
| F-API-01 | REST API `/api/v1`, API key (`X-Api-Key` header), published OpenAPI spec (`/openapi/v1.json`) and interactive reference (`/docs`, D-76) | v0.1 |
| F-API-02 | Documented SignalR hub for real-time clients | v0.3 |
| F-API-03 | **MCP server**: an AI assistant can query Portarr ("what is down?") (D-68 to D-70, [verticals/V5-ai-mcp.md](verticals/V5-ai-mcp.md)) and, when enabled, describe the fleet by editing the catalog (D-86); acting on the infrastructure is out of scope (D-31) | v0.2 (V5) |
| F-API-04 | Generic outgoing webhooks (Portarr events → third-party system) | v0.7 |
| F-API-06 | **Prometheus discovery endpoint** (*HTTP SD*): Prometheus automatically scrapes the exporters of the environments Portarr knows about (§6.4) | v0.4 |
| F-API-05 | **`portarr` Terraform provider**: declare apps, stacks and checks in the same code as the infrastructure they describe (D-19). Published on the Terraform Registry | v0.5 |

### 9.14 F-DAT — Databases and storage (D-12)

**F-DAT-01 · Database inventory** 🟡
- **Need**: know which databases exist, where they run and how large they are (UC-13).
- **Display** (Data → Databases): table database server → databases; engine, version, host workload, size, growth over 7 d / 30 d, number of connections, app(s) using it, last backup (F-BAK).

| Engine | Preferred source | Fallback |
|---|---|---|
| PostgreSQL | postgres_exporter (`pg_database_size_bytes`), or CloudNativePG metrics in a cluster | Read-only connection: `pg_database_size()` |
| InfluxDB (time series) | InfluxDB's native `/metrics` endpoint | InfluxDB API (buckets, size) |
| MySQL / MariaDB | mysqld_exporter | `information_schema.tables` |
| Redis | redis_exporter (`redis_memory_used_bytes`) | `INFO memory` |
| SQLite (databases embedded in apps, e.g. the *arr apps) | File size in the volume | — |
| MongoDB | mongodb_exporter | `dbStats` |

- **Discovery**: labels (`portarr.database=postgres`), known images (`postgres:*`, `mariadb:*`), or declaration in the catalog ❓ Q-42.
- **Phase**: v0.4

**F-DAT-02 · Storage space** 🟡
- **Display** (Data → Storage): per host, per disk or array, per volume or share: used / free, trend, forecast saturation date (F-MET-04). Who uses the most (top volumes, top databases).

| Level | Source |
|---|---|
| Hypervisor disks and array | Hypervisor API, node_exporter |
| A VM's file system | node_exporter in the VM |
| Docker volumes | Docker API (`system df`) ❓ cost |
| Kubernetes PersistentVolumes | kubelet (`kubelet_volume_stats_*`) via Prometheus |

- **Phase**: v0.4

### 9.15 F-BAK — Backups (D-12)

> **Gathered 2026-10-26.** Data is considered **precious**: a PostgreSQL database often comes with each new application, and some databases are business-critical (e.g. a time-series database that accumulates market data). Today, if a VM or a volume is lost, everything is lost. An S3 bucket exists, but backups are not organized. The wish: **proper management of databases and their backups**, relying on an existing, popular tool with a good API (D-17).

**Tooling study to be carried out (D-18)** 🟡 ❓ Q-50

| Context | Widespread candidates | What they bring | Integration point for Portarr |
|---|---|---|---|
| PostgreSQL on Kubernetes | **CloudNativePG** (CNCF operator) | Continuous backups to S3 (base + WAL), point-in-time recovery, everything declared in YAML | Kubernetes resources (`Backup`, `ScheduledBackup`, `Cluster` status) + Prometheus metrics |
| Kubernetes volumes and resources | **Velero** (CNCF) | Backup of namespaces and volumes to S3 | Kubernetes resources (`Backup`, `Schedule`) + Prometheus metrics |
| Files, volumes, dumps on Docker / VMs | **restic** (engine) with **Backrest** (UI + API) or **Kopia** (server with UI + API) | Encrypted, deduplicated backups to S3 | Backrest or Kopia API, or heartbeats |
| Database dumps on Docker | Generic "db-backup" containers (pg_dump, mysqldump, `influx backup` → S3) | Easy to plug in next to each database | Heartbeats (F-HLT-08) + S3 bucket verification (F-BAK-02) |

- **The key point of the study**: which tool exposes a **proper API** that Portarr can connect to, for each context (Kubernetes, Docker, VM).
- **Natural direction**: part of the fleet is migrating to Kubernetes. CloudNativePG + Velero for the cluster, and a restic-based tool for the rest, would cover most needs with very widespread tools. To be confirmed.
- **Study result** (2026-10-30), **choice** (2026-10-31): restic through Backrest and K8up (Q-50), see [verticals/V3-data-backups.md](verticals/V3-data-backups.md). Declared per data asset in the catalog (D-77 to D-82).
- **Portarr's role** ❓ Q-52: *observe* the backups made by the tool (consistent with D-03 and D-16), or also *configure* them (create a backup policy from Portarr when a database is added)?

**F-BAK-01 · Register of expected backups** 🟡
- **Need**: declare *what must be backed up, where and how often*, in order to verify that it is done (UC-14).
- **Model**: a **backup policy** = target (database, volume, VM, repo) + destination (S3 bucket + prefix, restic repository…) + expected frequency + expected retention.

```yaml
backups:
  - id: app-db
    target: { database: postgres@server-1/appdb }
    destination: { provider: s3-main, prefix: "backups/appdb/" }
    expectEvery: 24h
    keep: 14
    heartbeat: true        # the job also reports its execution (F-HLT-08)
```

- **Phase**: v0.4

**F-BAK-02 · Backup verification** 🟡
- **Checks**, from the simplest to the most reliable:

| Level | Check | Source |
|---|---|---|
| 1 | The job ran and succeeded | Heartbeat (F-HLT-08) |
| 2 | A new file is present at the destination, with a plausible size (not 0 bytes, not −50% compared with the previous one) | S3 provider: prefix listing |
| 3 | The number of retained backups matches the retention | S3 provider / backup tool |
| 4 | The backup can be restored (restore test) | ❓ Q-45: out of scope, or an external job that reports a heartbeat? |

- **Display** (Data → Backups): one row per policy: last backup ("26 h ago", in orange if beyond the expected frequency), size and trend, number retained, check status. Total volume per destination (and estimated cost ❓).
- **Rules**: `Critical` issue if there has been no valid backup for twice the expected frequency; `Warning` on a size anomaly.
- **Phase**: v0.4

**F-BAK-03 · Coverage** 🟡
- Highlight **databases and volumes without a backup policy** ("4 databases are not backed up").
- **Phase**: v0.5

**F-BAK-04 · Co-located backups** 🟡
- **Observation on a real fleet**: a daily backup existed, but it was stored **on the same machine** as the database. Losing the machine takes both with it.
- **Rule**: a backup whose destination is on the same environment (or the same physical host) as its source is flagged `Warning`: "backup not stored off-site". The 3-2-1 principle is recalled in the UI.
- **Phase**: v0.4

### 9.16 F-NET — Reverse proxy and routes (D-20)

**F-NET-01 · Route discovery** 🟡
- **Need**: know which subdomain serves which application, without entering it by hand.
- **Mechanism**: the reverse proxy provider supplies the list of routes: host name → upstream (container name, or IP:port) → options (auth, TLS). Portarr **resolves the upstream to a workload** (by container name on the same network, or by IP:port → environment → published port) and offers to link the route to the app.

| Reverse proxy | Method | Status |
|---|---|---|
| SWAG / nginx | Reading the `*.subdomain.conf` files (mounted read-only): `server_name`, `$upstream_app`/`$upstream_port` or `proxy_pass`, authentication `include` | ❓ Q-54 |
| Traefik | `/api/http/routers` and `/api/http/services` API | ❓ Q-54 |
| Nginx Proxy Manager | REST API | Later |
| Caddy | `/config/` admin API | Later |
| Kubernetes Ingress | Kubernetes API (`Ingress`, `IngressRoute`) | v0.3 |

- **Observation on a real fleet**: a single instance mixes several upstream styles (container name, hard-coded IP, direct `proxy_pass`). The parser must handle all three.
- **Phase**: v0.2

**F-NET-02 · Route status** 🟡
- For each route: does the upstream respond; is the route protected by SSO; is the TLS certificate valid (F-HLT-07).
- **Display**: "Exposure" column in Apps (🌐 public, 🔒 SSO, 🏠 LAN only); Infrastructure → Routes screen.
- **Phase**: v0.2

**F-NET-03 · Routing anomalies** 🟡
- **Observation on a real fleet**: routes point to non-existent or "placeholder" upstreams, duplicates serve the same app, backup files (`.bak`, `.save`) are left lying around, upstreams target IPs that are not in the inventory.
- **Detection**: dead route (upstream unreachable, or pointing to a stopped workload), orphan route (no linked app), app without a route, duplicates, upstream to an unknown host, hard-coded IP where a container name is possible.
- **Phase**: v0.3

### 9.17 F-DEMO — Demo mode

- `PORTARR_DEMO=true`: simulated providers, realistic fake data (outages, CVEs, updates), actions with no effect.
- **Use**: README screenshots, online demo, end-to-end tests, **mockups**.
- **Phase**: v0.2

---

### 9.18 F-MCP — MCP servers and workstations (D-110 to D-116)

Spec page: [verticals/mcp-servers.md](verticals/mcp-servers.md). The steps are the order of the work inside one pull request, not releases.

| ID | Feature | Phase |
|---|---|---|
| F-MCP-01 | **Catalog of MCP servers** (`mcpServers`): remote or local, headers and variables by name, default scope, optional link to an app; the single source of truth | step 1 |
| F-MCP-02 | **Rendering per client and scope**: the command and the file change that install a server in Claude Code, Claude Desktop, Cursor, VS Code with Copilot, Windsurf, Gemini CLI, Codex CLI, OpenCode or Zed, for the workstation's operating system; the implementations register themselves | step 1 |
| F-MCP-03 | **Health of remote servers**: state, last healthy, down since, kept across restarts; Unknown when Portarr could not run the check; never a probe of a workstation | step 1 |
| F-MCP-04 | **MCP tools** (read-only) to list servers, fetch a rendering, list workstations, fetch a workstation's plan; permission `mcp.use`; a Down server in `get_overview` | steps 1 and 2 |
| F-MCP-05 | **Workstations** (`workstations`): named machines with their clients and the servers wanted on each, and the plan to bring one in line (what to install, what to remove) | step 2 |
| F-MCP-06 | **Secrets by reference** to the operator's vault (`secretStore`): the vault key per secret, the provisioning command per operating system, the keys each workstation needs | step 3 |
| F-MCP-07 | **MCP menu**: Servers and Workstations tabs | steps 1 and 2 |

## 10. Non-functional requirements

| ID | Requirement | Target 🟡 |
|---|---|---|
| NF-01 | Footprint | < 250 MB of RAM, image < 200 MB, idle < 2% of a core for ~100 workloads |
| NF-02 | Responsiveness | Apps page < 1 s; status change visible < 5 s after detection |
| NF-03 | Target scale | Up to ~10 environments, ~500 workloads, ~200 apps |
| NF-04 | Resilience | A failing provider only affects its own entities; Portarr restarts without losing history |
| NF-05 | Retention | Check and event history: 90 days by default, configurable; automatic purge |
| NF-06 | Multi-architecture | amd64 and arm64 images |
| NF-07 | Configuration | Every startup setting can be overridden by an environment variable (`PORTARR__SECTION__KEY`) |
| NF-08 | Observability | `/metrics`, `/health/live`, `/health/ready`, optional structured JSON logs |
| NF-09 | Internationalization | English by default, French translation included; community translation files (D-26) |
| NF-10 | Accessibility | AA contrast, keyboard navigation, status never conveyed by color alone (icon + text) |
| NF-11 | Quality | Core test coverage > 70%; zero critical vulnerabilities at release |

---

## 11. Security

### 11.1 Threat model (summary) 🟡

| Risk | Mitigation |
|---|---|
| Portarr has access to the Docker socket, which is equivalent to being root on the host | **docker-socket-proxy** with only the required endpoints; read-only as long as actions are disabled |
| Provider secrets (tokens, kubeconfig) | Encrypted in the database (Data Protection API); never returned by the API; masked in logs |
| Container environment variables (often secrets) | Masked by default; clear-text display restricted to the admin, and audited ❓ |
| Account takeover | OIDC recommended; MFA delegated to the identity provider; short sessions |
| Destructive actions | Dedicated role, confirmation, audit log |
| Kubernetes access | Minimal RBAC provided (read-only ClusterRole + optional role for actions) |
| Internet exposure | Documented as possible behind a reverse proxy and SSO; security headers, CSP |
| An AI assistant connected over MCP reads the whole map at once | Endpoint off by default, per-user API keys scoped to the owner's role (D-97), per-tool permissions (D-98), read-only tools unless the write tools are enabled (D-86); answers without secrets (URLs without credentials or query, no labels, environment variables or connector endpoints), rate limit (D-70) |
| The API or an assistant rewrites the catalog | Off by default, `catalog.write` (D-92 to D-97), versioned writes (409), whole-file validation, atomic write with previous versions kept, audit file, rate limit, no secrets accepted in the knowledge fields (D-83 to D-86) |

### 11.2 Authentication and roles ✅ (step 1, V7)

- Modes: **local account** (form, cookie session; ✅ D-92), **OIDC** (planned step 2, D-99), **none** (trusted network): *removed*, login is always required.
- Roles are named sets of permissions (D-93); the four built-in ones, fixed:

| Role | Sees | Can act | Use |
|---|---|---|---|
| `Admin` | Everything (secrets are reserved: `secrets.view`) | Everything, including Settings and users | The operator |
| `Operator` | Every page except the catalog editor, users and settings | The chat (no change to Portarr's configuration, D-134) | Someone who reads the infrastructure without touching anything sensitive |
| `Observer` | Every view permission: apps, infrastructure, data, maintenance, assistant, system; Q-46 (logs, variables, internal addresses, masking) is open | Nothing | Showing off one's infra (live demo) |
| `Guest` | The apps launcher | Nothing | Sharing a few links |

- **Custom roles** (D-93) answer "several styles of view": the menu, the routes and the actions show what the role allows; the API refuses the rest.
- Per-user **scoped API keys**, read-only or full, never beyond the owner's role (D-97). The environment keys are deprecated.
- Open follow-ups: **masking for observers** ("showcase" mode that replaces IPs, internal host names and domains with aliases, Q-46); a **role's scope** restricted to stacks or tags (e.g. a `Guest` that only sees the `shared` tag); role mapping from OIDC groups or claims (D-99); confirm whether workload logs and environment variables (when they exist) stay under `infrastructure.view`.

---

## 12. Engineering and delivery

### 12.1 Repository structure 🟡

```
portarr/
├── src/                 # .NET solution (§6.3)
├── frontend/            # React + Vite + TypeScript
├── docs/                # SPEC, adr/, guides
├── deploy/
│   ├── compose/         # example docker-compose (+ socket-proxy)
│   ├── helm/            # Helm chart
│   └── terraform/       # example Terraform module
├── schemas/             # catalog JSON Schema
└── .github/             # CI/CD workflows, issue templates
```

### 12.2 CI/CD 🟡

> Detailed thresholds and checks are in [TESTING.md](TESTING.md) §5–6.

- **Pull request**: build, tests (unit + integration with Testcontainers), lint, SonarQube analysis, gitleaks, image build.
- **Main branch**: semantic-release (Conventional Commits) → tag, CHANGELOG, multi-arch image published to GHCR, Trivy scan of the published image, SBOM, cosign signature ❓.
- **Confidentiality guardrail**: pre-commit hook + CI job that rejects commits containing values from a deny-list (list stored outside the public repo).

### 12.3 Deliverables 🟡

| Deliverable | Phase |
|---|---|
| Image `ghcr.io/maflabs38/portarr` | v0.1 |
| Example `docker-compose.yml` | v0.1 |
| Helm chart | v0.3 |
| Terraform module | ❓ |
| Documentation site | ❓ |

---

## 13. Roadmap

🟡 Proposal, pending validation. Reordered on 2026-10-26 according to D-10: observability and alerting before convenience features. The launcher stays in v0.1 because it is cheap and serves as the foundation (catalog, auth, UI).

| Version | Theme | Features |
|---|---|---|
| **v0.1** | Foundation and launcher | F-CAT-01/02/03/06, F-CAT-04 (YAML), F-SET-01/05/06, F-SYS-01/05, F-API-01, OIDC + local auth |
| **v0.2** | See: health and inventory | Docker provider, **Kubernetes provider (inventory and pod state)**, reverse proxy provider, **F-NET-01/02**, **F-HLT-11**, **F-INV-06**, F-HLT-01/02/03/04/07, F-INV-01/02/03, real-time F-MET, F-CAT-04 (labels), F-SYS-02/03/06, F-SET-02/04/07, **E-00 Overview**, demo mode |
| **v0.3** | Get notified and diagnose | Hypervisor providers, **multi-node Kubernetes** (logs, remote nodes) and Loki, **F-NOT-01/02 (email)**, **F-NOT-04**, **F-HLT-08 heartbeats**, F-ISS-01, F-HLT-05/06, F-LOG-01/02, F-ACT-03, F-SYS-04, Helm chart |
| **v0.4** | Resources and data | Prometheus provider, F-MET-01, **F-MET-02 capacity**, **F-HLT-09 unexpected shutdowns**, **F-HLT-10 tunnels**, **F-DAT-01/02**, **F-BAK-01/02**, F-NOT-03, F-LOG-03 |
| **v0.5** | Maintenance | Registry, GitHub and endoflife.date providers, F-UPD-01/02/03, **F-UPD-04/05/06/07**, **F-SEC-04**, F-CAT-07 (dependency tracking), F-MET-04, F-BAK-03, F-INV-04, F-CAT-05 |
| **v0.6** | Security | Trivy, identity provider, F-SEC-01/02 |
| **v0.7** | Extend | Other notification channels, F-API-04 |
| **Never** | Act | Workload actions, IaC jobs, GitOps, PR creation, remediation (D-16, D-31) |

> **Slicing rule (D-17)**: each version only integrates the §7.0 reference tool for the capabilities it covers. The other §7.4 providers are future evolutions.
| **v1.0** | Stabilization | Frozen v1 API, complete documentation, online demo |

---

## 14. Question register

> Filled in as the interviews progress. Status: ❓ open · 💬 under discussion · ✅ resolved (with a reference to the decision).

| # | Topic | Question | Status |
|---|---|---|---|
| Q-01 | License | GPL-3.0 (like the *arr apps) or a more permissive license? | ✅ GPL-3.0 (D-27) |
| Q-02 | Language | English for code and docs; which languages for the UI? Should this spec be translated into English? | ✅ English for code and docs; UI in English + French (D-26) |
| Q-03 | Users | Who besides the operator will use Portarr, and for what? | ✅ A single operator first and foremost; secondarily observers (showing off one's system) and launcher guests (§3.1) |
| Q-04 | Roles | Which permission levels are actually useful? | ✅ For now (V7, D-93): permissions are a closed list; Admin, Operator, Observer and Guest are built in, custom roles cover the rest. Observer masking stays Q-46, per-role scope by stack or tag stays open (§11.2) |
| Q-05 | Launcher | How to navigate between stacks: tabs, sections, pages, customizable dashboard? | 💬 The launcher is secondary (D-10); the home page becomes the Overview (Q-43) |
| Q-06 | Mobile | What use on a phone? | ❓ |
| Q-07 | URLs | How to automatically pick the LAN or public URL? | ✅ By the address Portarr is opened on, with a Public/Local switch (D-46) |
| Q-08 | Catalog | Can the UI edit the catalog, or is it *as code* only? | ✅ Both (D-19); an app managed through config is read-only in the UI |
| Q-09 | Catalog | Priority between sources in case of conflict | 💬 The catalog file is the primary source (D-44); labels and UI come later |
| Q-10 | Actions | Which actions from the first version, and which ones never? | ✅ None: Portarr never acts on the infrastructure (D-31) |
| Q-12 | Status | How to distinguish "stopped on purpose" from "went down"? | 💬 F-HLT-09 approach: any shutdown with no recorded action or maintenance is "unexpected" |
| Q-14 | VM | Which view of a VM matters: inside, hypervisor, or both? | ✅ Both, correlated (D-11) |
| Q-15 | Metrics | How to express CPU (cores, %, relative to what)? | ✅ vCPU and RAM consumed, everywhere (D-33) |
| Q-16 | Logs | How much history in the live view; do we need logs persisted outside Loki? | ❓ |
| Q-17 | Notifications | Priority of notifications in the roadmap | ✅ High: email from v0.3 (D-10) |
| Q-20 | Collection | Will an agent ever be needed (unreachable hosts, NAT, VPS)? | ✅ Yes, optional and read-only, as the simple way to connect a machine (D-100, D-101, [ADR 0010](adr/0010-optional-read-only-agent.md)). A worker VPS behind a tunnel is still collected through the cluster (§4.4); an agent that connects out (NAT) is a later step |
| Q-21 | Extensibility | Providers compiled into the application or dynamically loaded plugins? | ✅ One class library per connector, compiled in (D-35) |
| Q-22 | systemd | Should services outside containers be monitored, and how? | ❓ |
| Q-23 | Data | Dapper + FluentMigrator (like Sonarr) or EF Core? | ✅ Dapper + FluentMigrator (D-28) |
| Q-24 | UI | Faithful *arr look or a modern design system? | ❓ |
| Q-25 | Security | Does Portarr embed Trivy, or require an external Trivy server? | ✅ Neither: an optional companion runs the Trivy command line, Portarr reads it through a connector (D-41, amended by D-131) |
| Q-26 | Updates | Are host OS packages in scope? | ❓ |
| Q-27 | Drift | Should we detect what runs outside IaC? | ❓ |
| Q-28 | Updates | Should Portarr open PRs on IaC repos (Renovate's role)? | ✅ Not in v1 (D-16); possible evolution |
| Q-29 | Security | Should exposure be mapped (ports, apps without authentication)? | ❓ |
| Q-30 | Metrics | Do we need business widgets per app? | ❓ |
| Q-31 | *arr | Do we need a specific integration with the *arr apps (queue widgets…)? | ❓ |
| Q-32 | AI | Is an MCP server part of the vision? | ✅ Yes, read-only, with a generated knowledge base (D-68, D-69) |
| Q-40 | Name | Are the existing `portarr` namesakes (Plex portal, qBittorrent utility) acceptable? | ❓ |
| Q-41 | Backups | What are backups made (or will they be made) with, and to where? | 💬 Today: a hypervisor plugin (weekly, local), Kubernetes CronJobs and scripts (daily, local); nothing off-site. Target: local array + S3 (D-61, Q-50) |
| Q-42 | Databases | Which engines, how they run (dedicated container per app, shared server), and how should Portarr discover them? | ✅ Discovered from storage: known images or data paths, Kubernetes claims (D-60) |
| Q-43 | Home page | Is the home page the Overview (global view) or the launcher with a status banner? | ❓ |
| Q-44 | Summary | What cadence and what content for the periodic summary? | ❓ |
| Q-45 | Backups | Are restore tests part of the need? | ❓ |
| Q-46 | Observer | What is an observer allowed to see of your real system, and what must stay hidden? | 💬 Settled when C2 is built |
| Q-47 | Desktop | For a desktop app, what do we want to track: only the repository (dependencies, releases), or also the version actually installed on workstations? | ✅ Developer view only: dependencies, vulnerabilities, library evolution, framework end of life. No usage statistics (F-UPD-07) |
| Q-48 | Forges | GitHub only, or also GitLab / Gitea? Private repositories included? | ✅ GitHub only, private repositories included (D-39) |
| Q-49 | Tunnels | Which tunnel technology, and does it expose metrics? | ❓ |
| Q-50 | Backups | Which reference backup tool(s) (study §9.15)? | ✅ restic, with Backrest (hosts, VMs) and K8up (cluster), chosen 2026-10-31; existing CronJobs keep the local copy; see [verticals/V3-data-backups.md](verticals/V3-data-backups.md) and [companions.md](companions.md) (D-77 to D-82) |
| Q-51 | Hypervisor | v1 reference hypervisor: the project's own (Unraid) or the most widespread (Proxmox)? | ✅ Unraid in v1 (D-40); the Proxmox node and its LXC containers followed (D-128) |
| Q-52 | Backups | Does Portarr only observe backups, or does it also configure them? | ✅ Observe and report only (D-43) |
| Q-53 | Rules | Do "rules" on app and stack state only trigger alerts, or also automatic actions (restart)? This touches on D-16 | ✅ Alerts only, never automatic actions (D-31) |
| Q-54 | Reverse proxy | v1 reference reverse proxy: SWAG/nginx (dogfooding) or Traefik (the most widespread)? | ✅ Several chained proxies; SWAG/nginx first (D-42) |
| Q-56 | Ecosystem | Does the project ship the collector kit (Ansible role, Helm, companion stack), or only document what needs to be installed? | ✅ Not shipped; documented per connector (D-38) |
| Q-57 | Alerts | Who owns the alerting rules: Portarr alone (a single place), or Prometheus/Alertmanager, whose alerts Portarr receives? | ✅ Evaluated by the tools, received by Portarr; editable only by pushing to the tool (D-37) |
| Q-58 | Hosting | Where does Portarr itself run, given that it must not go down along with what it monitors? | ✅ On the hypervisor host (D-34); going down with it is accepted (D-40) |
| Q-59 | Logs | v1 reference log backend: Loki or Elasticsearch / OpenSearch? | ✅ Loki + Prometheus + Grafana (D-22); Elasticsearch / OpenSearch as a later provider |
| Q-60 | Maintenance | Private images (GHCR packages of the operator's own apps) cannot be checked anonymously: reuse the GitHub token (needs *packages: read*) or declare registry credentials per registry? | ❓ |
| Q-61 | MCP | Named sets of MCP servers that a workstation includes? | 🟡 No: each workstation lists the servers wanted on it |
| Q-62 | MCP | May a workstation plan say "remove X"? | 🟡 Yes, for a server of the catalog that is not wanted there, "if present", shown and approved by the operator |
| Q-63 | MCP | Where does the MCP menu entry sit, and can the chat use it? | 🟡 A menu of its own like Infrastructure; the chat uses the MCP tools like any client; the Assistant page (Portarr's own MCP server) stays |
| Q-64 | MCP | Should a Down MCP server appear in the attention list of the overview tool? | 🟡 Yes, at once, with the time since; local (`stdio`) servers are not tracked |
| Q-65 | MCP | Should Portarr push the configuration to a machine, rather than the machine's assistant fetching it? | 🟡 Not now: it would need an agent or a credential on every machine (D-31). The assistant fetches the plan and applies it with the operator's approval; to revisit if that proves too manual |
| Q-66 | MCP | Should a machine's existing configuration be imported into the catalog? | 🟡 No: Portarr is the master and the configuration flows one way (D-110); the operator describes a server in the catalog |
| Q-55 | Positioning | Should Portarr replace an existing launcher (Homarr, Homepage) and a container tool (Portainer), or coexist with them? | ❓ |

---

## 15. Glossary

| Term | Definition |
|---|---|
| *arr | Family of media management applications (Sonarr, Radarr, Prowlarr…) sharing the same architecture |
| Provider | Configurable connector to an external system (§7) |
| Capability | Type of data or operation a provider can supply (§7.2) |
| Workload | A running unit: container, pod, VM, service |
| Stack | Group of apps and workloads deployed together |
| Socket-proxy | Filtering proxy in front of the Docker socket, which limits the accessible endpoints |
| IaC | *Infrastructure as Code* (Terraform, Ansible, Helm…) |
| ADR | *Architecture Decision Record*: a short document recording a decision and its rationale |

---

## 16. Changelog

| Date | Change |
|---|---|
| 2026-10-26 | Created. Decisions D-01 to D-09. Renamed Labarr → Portarr. First complete draft of sections 1 to 15. |
| 2026-10-26 | Interview #1 (original need). Added the §1.2.1 observations, D-10 (observability first), D-11 (outside and inside correlated), D-12 (data in scope). UC-11 to UC-16. New Overview and Data menus, E-00 screen. New features F-HLT-08 (heartbeats), F-HLT-09 (unexpected shutdowns), F-MET-02 extended (overcommitment), F-MET-04 (forecasting), F-NOT-03 (summary), F-DAT, F-BAK. Email, heartbeat, S3, database and backup tool providers. Roadmap reordered. Q-41 to Q-45. |
| 2026-10-26 | Interview #1 (continued, users). Observer and Guest personas, Admin / Operator / Observer / Guest roles, "showcase" mode with masking. Q-03 resolved, Q-46 added. |
| 2026-10-26 | Interview #2 (fleet and maintenance). D-13 (VMs, Kubernetes and Docker as first-class), D-14 (maintenance includes the code), D-15 (all apps tracked, including thick clients). Model: App type and origin, code / deployment Source, Version, distributed cluster §4.4. GitHub, endoflife.date and tunnel providers. Features F-CAT-07, F-HLT-10, F-UPD-04/05/06, F-SEC-04, F-NOT-04. "Updates" menu broadened into "Maintenance". Q-47 to Q-49. |
| 2026-10-26 | Interview #3 (scope and tooling). D-16 (Portarr informs, the operator acts: no GitOps or automation in v1), D-17 (one popular reference tool per capability, §7.0), D-18 (what → tool → integration method). F-UPD-07 (dependency evolution, developer view). Backup tooling study (§9.15). InfluxDB added to databases. Q-28 and Q-47 resolved, Q-50 to Q-52 added. |
| 2026-10-26 | Interview #4 (core of the model) and inventory of a real fleet. D-19 (Application and Stack, created via UI or config), D-20 (reverse proxy as the source of URLs), D-21 (validation against a real fleet). critical/optional roles and stack viability rule. New F-NET domain (routes). F-HLT-11, F-INV-05, F-BAK-04 and F-API-05 (Terraform provider) derived from the observations. Q-08 resolved, Q-53 to Q-55 added. |
| 2026-10-26 | Triage of the containers of a real fleet (90 containers). F-INV-06 (origin from labels, inferred dependencies, database with no consumer), dead route to a stopped workload (F-NET-03). Kubernetes inventory moves to v0.2: a large part of the fleet is migrating to a cluster. |
| 2026-10-26 | Ecosystem (§6.4): three circles (core, per-environment collectors, shared backends), collector kit per environment type, operating levels 0 to 3, kit delivered as IaC, Prometheus discovery (F-API-06). Q-56 to Q-58. |
| 2026-10-26 | ELK / Grafana stack comparison. D-22: Grafana stack (Prometheus, Loki, Grafana, OpenTelemetry collection via Alloy) as the reference; Elasticsearch / OpenSearch as a later provider. Q-59 resolved. |
| 2026-10-26 | Feedback on the v1 mockups. New art direction (§8.3), real icons per app, F-MET-05 (interactive resource explorer VM → pods, with access to logs). |
| 2026-10-28 | Design guidelines (DESIGN.md, based on Sonarr's frontend code), testing strategy (TESTING.md), implementation plan (IMPLEMENTATION_PLAN.md), repo CLAUDE.md. D-23 to D-25. |
| 2026-10-28 | Translated to English (D-26). |
| 2026-10-28 | Interview #5 (technical choices). D-27 (GPL-3.0), D-28 (Dapper + FluentMigrator), D-29 (xUnit v3 + NSubstitute + AwesomeAssertions), D-30 (collect and report, no computation), D-31 (never acts; declarative configuration through tool APIs only), D-32 (standalone first), D-33 (vCPU and RAM everywhere), D-34 (runs on the hypervisor host). F-ACT-01/02 out of scope. Q-01, Q-10, Q-15, Q-23, Q-53, Q-58 resolved; Q-21, Q-56, Q-57 under discussion. |
| 2026-10-28 | Interview #6 (technical choices, continued). D-35 (one library per connector), D-36 (pushing configuration to tools allowed, tool logic forbidden), D-37 (alerts evaluated by the tools), D-38 (collector kit not shipped), D-39 (GitHub only), D-40 (hypervisor as a first-class environment, Unraid first). Q-21, Q-48, Q-51, Q-56, Q-57 resolved. |
| 2026-10-28 | Interview #7. D-41 (vulnerabilities of running images in scope, Trivy server), D-42 (no fixed access topology, chained reverse proxies), D-43 (backups observed only). Q-25, Q-52, Q-54 resolved; remaining questions are settled when the vertical that needs them starts. |
| 2026-10-29 | Feedback on the first MVP preview. D-44 (catalog file as primary source), D-45 (container state and healthcheck on tiles), D-46 (public and LAN URLs, LAN derived from published ports), D-47 (icon resolution and server-side cache), D-48 (apps made of several workloads), D-49 (one spec page per vertical). Q-07 resolved. First vertical page: [verticals/V1-launcher-docker.md](verticals/V1-launcher-docker.md). |
| 2026-10-29 | Second vertical: [verticals/V2-checks-external-apps.md](verticals/V2-checks-external-apps.md) (Checks, infrastructure and external apps). D-50 (HTTP checks on by default, with opt-out), D-51 (check history in memory), D-52 (TLS expiry thresholds), D-53 (Cloudflare environments, token by environment variable). |
| 2026-10-30 | Maintainer feedback on V2 (renamed "Checks, infrastructure and external apps"). D-54 (live Infrastructure dashboard, in-memory window), D-55 (Kubernetes connector over HTTPS), D-56 (rollout-proof Kubernetes selectors), D-57 (Docker host usage = sum of containers, host metrics seam), D-58 (Chart.js with design tokens). Checks page and Workloads list removed. |
| 2026-10-30 | Maintainer feedback on the Infrastructure page: live cadence (Docker 3 s, Kubernetes at metrics-server's resolution, 2 s refresh, 10-minute window, age of the last sample), compact side-by-side cards, consumer bars scaled to the heaviest. D-59 (machines hosted as VMs on another environment: `host`, `nodeHosts`; hypervisor memory and CPU split into containers, VMs and free). |
| 2026-10-30 | Third vertical page: [verticals/V3-data-backups.md](verticals/V3-data-backups.md) (Data and backups, V10 + V11 merged and pulled forward). D-60 (data assets discovered from storage), D-61 (known backup jobs in the catalog, coverage and 3-2-1), D-62 (`IBackupSource`, Kubernetes CronJob source), D-63 (Data page). Backup tool proposal for Q-50. Q-41 and Q-42 answered. |
| 2026-10-30 | Fourth vertical page: [verticals/V4-maintenance.md](verticals/V4-maintenance.md) (Maintenance, V12 pulled forward). D-64 (code repositories scanned from `sources: github:`, on / off / unknown security features), D-65 (repository ↔ app links), D-66 (anonymous registry lookups, same-shape tag comparison, honest unknowns), D-67 (Maintenance page: attention list and two sub-tabs). Q-60 added. |
| 2026-10-30 | Fifth vertical page: [verticals/V5-ai-mcp.md](verticals/V5-ai-mcp.md) (AI, plan entry V16 pulled forward). D-68 (MCP server, read-only tools over the existing views), D-69 (generated Markdown knowledge base), D-70 (off by default, API key until C2, no secrets), D-71 (Assistant page). Q-32 resolved. |
| 2026-10-31 | Accepted plan, step 1 (host truth): D-72 (node_exporter read every second, formulas, `hostMetrics` and `kubernetes.nodeExporter`), D-73 (SSE stream at 1 s), D-74 (host memory ring summing to the total). Companion tools page ([companions.md](companions.md)) and [connectors/node-exporter.md](connectors/node-exporter.md). |
| 2026-10-31 | Accepted plan, steps 2 and 3: D-75 (Maintenance filters from its figures, freshness and a rate-limited manual refresh), D-76 (OpenAPI document and Scalar reference at `/docs`, CSP exception). F-API-01 gains its published OpenAPI document. |
| 2026-10-31 | Accepted plan, step 4 (declarative data): D-77 (data declared in `data:`, discovery and `backups:` removed), D-78 (importance = accepted loss window, targets and sources), D-79 (seven states since the 2026-10-31 amendment, worst per asset, critical off-site coverage), D-80 (Backrest connector), D-81 (K8up and CronJob connectors), D-82 (Data page). D-60 and D-61 are superseded, D-62 and D-63 amended. Q-50 resolved (restic: Backrest + K8up). Companions: [companions.md](companions.md#backrest). |
| 2026-10-31 | Accepted plan, step 5 (writable catalog): D-83 (text-level editing of the catalog file, versions, backups, comments kept), D-84 (knowledge: notes, access, machines, links, providers; no secrets), D-85 (writes off by default, API key, rate limit, audit file), D-86 (MCP write tools). D-44 refined, D-68 amended. ADR [0007](adr/0007-text-level-catalog-editing.md). |
| 2026-10-31 | Identity badge: D-91 (`portal:` section of the catalog, name and logo in the branding folder, `/api/v1/portal`, `get_portal` and `set_portal`, sidebar badge and Identity card). |
| 2026-10-31 | C2 step 1 pulled forward as [verticals/V7-accounts.md](verticals/V7-accounts.md): D-92 (local accounts, cookie session, lockout, first run), D-93 (roles = permission sets, built-ins, custom roles), D-94 (policy per endpoint, CSRF), D-95 (user menu, profile, avatar, Users & Auth), D-96 (audit), D-97 (per-user API keys, deprecated shared keys), D-98 (chat and MCP per user), D-99 (OIDC planned). D-70, D-85, D-89 amended; Q-04 settled for now. ADR [0009](adr/0009-local-accounts-and-permission-based-roles.md). |
| 2026-10-31 | Consolidation, data states: D-79 amended (Waiting for first run, Not set up and Unknown are three different situations; none of them is "at risk"; critical off-site copies pending a first run are counted apart) and D-82 filters (`waiting`, `not-set-up`). |
| 2026-10-31 | The optional read-only agent: D-100 (the agent, its endpoints, read-only by construction), D-101 (the agent catalog key, Kubernetes in-cluster authentication and manifest), [ADR 0010](adr/0010-optional-read-only-agent.md); Q-20 resolved; D-30, D-38 and D-72 amended; §6.2 principle 1. Replaces the design proposal. |
| 2026-10-31 | The reader: D-102 amends D-100 and D-101 ([ADR 0011](adr/0011-reader-speaking-the-existing-protocols.md) supersedes ADR 0010 for the name, the API and the connector): it speaks the two protocols Portarr already reads, `reader:` is read as `docker:` and `hostMetrics:`, `tokenEnv` is confined to the `PORTARR_READER_` namespace, one reason code for a missing token, and the reader is written in Rust. |
| 2026-10-31 | D-103: the Kubernetes API server is https-only unless `kubernetes.allowInsecure: true` (amends D-55). |
| 2026-10-31 | D-104: `check-failed` (Unknown, not Down) and `invalid-address` reasons (amends D-50, D-72). |
| 2026-11-01 | D-105: connectors own their environment settings ([ADR 0013](adr/0013-connectors-own-their-environment-settings.md), completes D-35). |
| 2026-11-01 | D-108: the secret variables a catalog names are confined to each connector's namespace (resolves #45). D-109: releases are decided by semantic-release from `main` ([ADR 0014](adr/0014-releases-with-semantic-release.md)). |
| 2026-11-01 | D-106: a Kubernetes selector matches any labels, `app:` stays its shorthand (amends D-56). |
| 2026-11-01 | D-107: the host agent interval is optional per machine, every second by default (amends D-72). |
| 2026-11-12 | MCP servers and workstations, reworked around one principle (Portarr is the master, the configuration flows one way): [verticals/mcp-servers.md](verticals/mcp-servers.md), F-MCP-01 to F-MCP-07, D-110 to D-116 (the catalog describes the MCP servers and the workstations, assistants fetch the plan and apply it, the server is checked and never the workstation, secrets stay in the operator's vault, no import of a machine's configuration), Q-61 to Q-66, a menu entry MCP (§8.1). |
| 2026-11-13 | The reader is retired (D-117, [ADR 0017](adr/0017-the-reader-is-retired.md); supersedes D-100 to D-102 and ADR 0010 and 0011): node_exporter and the Docker API stay the sources. |
| 2026-11-13 | Platform versions for Orchestrarr: D-118 (a machine's system is read from node_exporter and the Kubernetes node information) and D-119 (`platforms[]`, support dates from endoflife.date, K3s lines from update.k3s.io), [ADR 0018](adr/0018-platforms-are-reported-from-the-tools-portarr-reads-and-two-public-sources.md). |
| 2026-11-13 | Infrastructure page: the graphics card of a Docker host (D-120, [ADR 0019](adr/0019-the-gpu-is-read-from-a-standard-exporter.md)), free memory counts the cache, top consumers ranked by CPU or RAM, the chat's notices behind a bell (D-121). |
| 2026-11-16 | The catalog is Portarr's own configuration and is writable (D-122 to D-125, [ADR 0020](adr/0020-the-catalog-is-writable-and-a-connection-change-waits-for-approval.md); D-126 to D-128 in [ADR 0021](adr/0021-a-host-without-an-engine-and-a-proxmox-node-are-runtimes.md); amends D-16, D-31 and D-86): Settings, Catalog page, dry run, pending changes for connections, export; `runtime: machine`, disk and network gauges and the Proxmox LXC connector (D-126 to D-128). |
| 2026-11-25 | Mail to the operator, in categories (D-129, [ADR 0022](adr/0022-portarr-writes-to-the-operator-through-the-shared-notification-package-in-categories.md), [verticals/notifications.md](verticals/notifications.md)): apps, infrastructure, data and maintenance, one HTML mail per category, own settings, quiet defaults, maintenance off; first slice of F-NOT-01 to F-NOT-04. Amends D-16 and D-31 (a mail to the operator is not an action on the infrastructure). |
| 2026-11-25 | Alerts described, not only counted (D-130, [verticals/V4-maintenance.md](verticals/V4-maintenance.md)): each Dependabot, code scanning and secret scanning alert carries its package, range, fixed version, identifiers, location and link, on the Maintenance page and in `get_maintenance`. |
| 2026-11-25 | Vulnerabilities of the images that run (D-131, [ADR 0023](adr/0023-image-vulnerabilities-are-read-from-a-scanner-companion.md), [connectors/trivy.md](connectors/trivy.md); amends D-41): an optional scanner companion (`scanner/`) runs the Trivy command line one image at a time, Portarr reads it through a connector and shows, per running image, the counts by severity, those that have a fix and the worst findings; a critical vulnerability with a fix is a danger on the Maintenance page. Trivy's server mode is not used. |
| 2026-11-25 | Vulnerabilities of a release (D-132, [ADR 0024](adr/0024-the-vulnerabilities-of-a-release-are-read-from-its-sbom.md), [connectors/trivy.md](connectors/trivy.md); extends D-131): the scanner companion accepts a second target kind, `release`, reads the SBOM published with a repository's latest GitHub release and runs `trivy sbom`; `sources.github.releases` links a source repository to the one that publishes its builds; `releaseVulnerabilities` on each repository, attention `release-critical-vulnerabilities` and `release-vulnerabilities`. |
| 2026-11-26 | Known exploited and likely exploited vulnerabilities (D-133, [ADR 0025](adr/0025-known-exploited-and-likely-exploited-vulnerabilities.md), [connectors/threat-intel.md](connectors/threat-intel.md); extends D-131 and D-132): CISA's KEV catalog and FIRST's EPSS scores, downloaded whole once a day (nothing about the fleet leaves Portarr), enrich each finding with `exploited` and `epss`; known exploited findings first; attention `known-exploited-vulnerabilities` (danger, fix or no fix) and `threat-intel-error`; `threatIntel` in the report; `PORTARR__THREATINTEL__*` settings. |
| 2026-11-26 | The catalog has no approval step, the role decides (D-134, [ADR 0026](adr/0026-the-catalog-has-no-approval-step.md); amends D-93, D-123 and D-125): an edit is written at once or refused; the pending queue, its endpoints, the Pending tab and `catalog.pending.json` are removed; the Operator no longer holds `catalog.write` (it reads, changes nothing, sees no Settings); how a host is reached needs `settings.manage`. |
| 2026-11-30 | The review agents come from review-kit and follow its rules (D-135, [ADR 0027](adr/0027-the-review-agents-come-from-review-kit-and-follow-its-rules.md)): three levels, at most five findings, two rounds; `docs/THREAT-MODEL.md` and `.claude/review/` hold what is Portarr's own. |
| 2026-12-01 | OAuth on the MCP endpoint for hosted assistants (D-136, [ADR 0028](adr/0028-oauth-on-the-mcp-endpoint-for-hosted-assistants.md); first part of D-99): the protected resource metadata (RFC 9728) and its address in the 401, access tokens from the configured issuer for this resource accepted on `/mcp` as the account linked to their subject, the link edited in Settings, Users; a token no account is linked to gets a 403 and a line in the activity. |
| 2026-12-20 | The CPU of an LXC container declared as a machine is read from its Proxmox node (D-137, [ADR 0029](adr/0029-the-cpu-of-a-container-is-read-from-its-hypervisor.md)). |
