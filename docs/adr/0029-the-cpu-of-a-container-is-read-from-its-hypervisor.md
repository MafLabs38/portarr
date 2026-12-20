# 0029 — The CPU of a container declared as a machine is read from its hypervisor

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-20
- **Spec**: D-137 (amends D-72 for these machines; follows [0021](0021-a-host-without-an-engine-and-a-proxmox-node-are-runtimes.md))

## Context

An LXC container can be declared as a machine of its own (`runtime: machine`, or a Docker host) that names its Proxmox node as `host`, with a node_exporter inside. Inside an LXC, lxcfs's `/proc/stat` lists the container's cpus with the **host's** counters for them: everything every guest runs on those cpus, not the container's use. Measured over 60 s on an idle container: node_exporter counted 64.9 s of CPU, the node's cgroup of the container 9.7 s (the host's activity on those two cpus was 65.4 s). A VM has its own kernel and is not affected.

## Decision

- A hypervisor connector may implement `IContainerCpuSource`: given its environment and a machine id, it returns the container's cores and the cores it uses, or nothing when the machine is not one of its containers. Proxmox implements it from `GET /nodes/<node>/lxc` (`cpus`, and `cpu` as a fraction of them), read at most every 5 s.
- **Match**: the container whose Proxmox name equals the machine's id (the environment id for a single machine), case ignored; no match, or two containers with that name, is not a container.
- The host agent monitor replaces, for such a machine, the CPU of the node_exporter reading: the cores become the container's (its limit, rounded up), the load its use of them; the per-cpu bars and the I/O wait are left out (the host has no per-cpu view of a container). Memory, disks, network and system stay node_exporter's. Every reader of the machine (API, live stream, chart, MCP, the guest line on the hypervisor's card) gets the corrected figures, because they all read that one reading.
- **When the hypervisor cannot be read**: a machine it last called a container shows no CPU (unknown) rather than its host's; a machine it never answered for keeps node_exporter's figures (without the hypervisor nothing tells a container from a VM).

## Consequences

- An LXC machine's CPU refreshes as often as Proxmox measures it (a few seconds), not every second.
- node_exporter's load average and temperature inside an LXC are still the host's (lxcfs does not virtualise them by default); they are not corrected here.

## Alternatives considered

- **Detect an LXC from node_exporter alone** (cpus whose counters are all zero). Rejected: it says nothing about the usage, and a container allowed every cpu of its host has none.
- **Show an LXC only as a workload of its node** (D-128). Kept as the default; this ADR only makes the declared machine honest when the operator also wants its card.
