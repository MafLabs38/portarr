# Architecture Decision Records

One file per structural decision, numbered in order: `NNNN-title.md`. Each ADR matches a `D-xx` row in the [spec](../SPEC.md#2-frozen-decisions).
An accepted ADR is never edited to change its decision: a new ADR supersedes it.

| ADR | Decision | Spec |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | — |
| [0002](0002-arr-like-stack.md) | *arr-like stack: one container, .NET 10 API, React frontend | D-02, D-04, D-05, D-06 |
| [0003](0003-license-gpl-3.md) | GPL-3.0 license | D-27 |
| [0004](0004-dapper-and-fluentmigrator.md) | Dapper + FluentMigrator for data access | D-28 |
| [0005](0005-backend-test-stack.md) | xUnit v3, NSubstitute, AwesomeAssertions on Microsoft.Testing.Platform | D-29 |
| [0006](0006-repository-layout.md) | Monorepo layout and one assembly per layer and per connector | D-35 |
| [0007](0007-text-level-catalog-editing.md) | Text-level catalog editing: comments kept, only changed nodes re-emitted | D-83 |
| [0008](0008-headless-agent-cli-behind-an-adapter.md) | A headless agent CLI behind an adapter, not a terminal | D-87, D-88 |
| [0009](0009-local-accounts-and-permission-based-roles.md) | Local accounts, cookie session and permission-based roles | D-92 to D-99 |
| [0010](0010-optional-read-only-agent.md) | An optional, read-only Portarr agent as the simple way to connect a machine (superseded by 0011, then by 0017) | D-100, D-101 |
| [0011](0011-reader-speaking-the-existing-protocols.md) | The reader: a read-only component that speaks the protocols Portarr already reads (superseded by 0017) | D-102 |
| [0012](0012-kubernetes-reuses-the-node-exporter-parser.md) | The Kubernetes connector reuses the node_exporter parser | D-72 |
| [0013](0013-connectors-own-their-environment-settings.md) | Connectors own their environment settings | D-105 |
| [0014](0014-releases-with-semantic-release.md) | Releases are decided by semantic-release from main | D-109 |
| [0015](0015-review-findings-are-answered-in-a-register-the-agents-read.md) | Review findings are answered in a register the agents read; a serious one not fixed is the maintainer's to accept | — |
| [0016](0016-mcp-servers-are-defined-in-portarr-and-replicated-onto-machines.md) | MCP servers are defined in Portarr and replicated onto machines, never the other way | D-110 to D-116 |
| [0017](0017-the-reader-is-retired.md) | The reader is retired: node_exporter is the host source | D-117 |
| [0018](0018-platforms-are-reported-from-the-tools-portarr-reads-and-two-public-sources.md) | Platforms are reported from the tools Portarr reads and two public sources | D-118, D-119 |
| [0019](0019-the-gpu-is-read-from-a-standard-exporter.md) | The GPU is read from a standard exporter | D-120 |
| [0020](0020-the-catalog-is-writable-and-a-connection-change-waits-for-approval.md) | The catalog is writable, and a change of connection waits for approval (approval superseded by 0026) | D-122 to D-125 |
| [0021](0021-a-host-without-an-engine-and-a-proxmox-node-are-runtimes.md) | A host without an engine and a Proxmox node are runtimes | D-126 to D-128 |
| [0022](0022-portarr-writes-to-the-operator-through-the-shared-notification-package-in-categories.md) | Portarr writes to the operator through the shared notification package, in categories | D-129 |
| [0023](0023-image-vulnerabilities-are-read-from-a-scanner-companion.md) | The vulnerabilities of the images that run are read from a scanner companion | D-131 |
| [0024](0024-the-vulnerabilities-of-a-release-are-read-from-its-sbom.md) | The vulnerabilities of a release are read from its SBOM | D-132 |
| [0025](0025-known-exploited-and-likely-exploited-vulnerabilities.md) | Known exploited and likely exploited vulnerabilities | D-133 |
| [0026](0026-the-catalog-has-no-approval-step.md) | The catalog has no approval step: the role decides | D-134 |
| [0027](0027-the-review-agents-come-from-review-kit-and-follow-its-rules.md) | The review agents come from review-kit and follow its rules | D-135 |
| [0028](0028-oauth-on-the-mcp-endpoint-for-hosted-assistants.md) | OAuth on the MCP endpoint for hosted assistants | D-136 |
| [0029](0029-the-cpu-of-a-container-is-read-from-its-hypervisor.md) | The CPU of a container declared as a machine is read from its hypervisor | D-137 |
