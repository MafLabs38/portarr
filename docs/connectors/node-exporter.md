# node_exporter connector

Reads a machine's **node_exporter** every second (D-72): the machine as its kernel counts it, which its runtime connector cannot see (a Docker host only sees its containers, metrics-server refreshes every ~15 s). Installation: [companions.md](../companions.md#node_exporter). Catalog: [catalog.md](../catalog.md#host-metrics-node_exporter).

## What is read

One `GET` of the `/metrics` URL per machine and second, `Accept-Encoding: gzip`, 3 s timeout, no redirects, no credentials. The answer is streamed line by line; only these families are parsed, every other line is skipped unread, a malformed line is skipped, and an answer over 8 M characters is refused (a large host answers a few hundred kB):

| Metric | Use |
|---|---|
| `node_cpu_seconds_total{cpu,mode}` | Load, I/O wait, load per core |
| `node_memory_MemTotal_bytes`, `MemAvailable`, `MemFree` | Memory ring (required: without `MemTotal` and `MemAvailable` the read fails) |
| `node_memory_Buffers_bytes`, `Cached`, `SReclaimable` | Kernel cache, informative (MCP, API) |
| `node_memory_SwapTotal_bytes`, `SwapFree` | Swap bar |
| `node_load1` | Load average |
| `node_os_info{id,pretty_name,version_id}` | The operating system (D-118): `id` is `/etc/os-release`'s `ID` (the key of the support dates), `pretty_name` the text shown, `version_id` the version. Present when node_exporter sees the host's `/etc/os-release` (a container needs `--path.rootfs` on the host root) |
| `node_uname_info{release}` | The kernel release (D-118) |
| `node_filesystem_size_bytes`, `node_filesystem_avail_bytes{device,fstype,mountpoint}` | The disks (D-127): one gauge per device (its shortest mount) and one per ZFS pool (the sum of what its datasets reference plus the pool's free space; zvols and snapshots are not seen by the exporter, so it is a lower bound), for the filesystems that hold data (ext2/3/4, xfs, btrfs, zfs, f2fs, vfat, exfat, ntfs, ntfs3, fuseblk); tmpfs, overlay, snaps, network shares, `/run`, `/boot/efi` and the container engines' mounts are left out; the 8 largest. Used = size − available. The gauge turns orange from 90 % and red from 95 % |
| `node_network_receive_bytes_total`, `node_network_transmit_bytes_total{device}`, `node_time_seconds` | The traffic (D-127): bytes per second between two reads by the exporter's own clock, summed over the physical cards; loopback, bridges, VM and container interfaces, tunnels and bonds are left out (a bridge carries what its card already counted). A card is whatever remains, so Proxmox's `nic0` counts |
| `node_hwmon_temp_celsius{chip}` | CPU temperature: the hottest sensor of a CPU chip (`coretemp`, `k10temp`, `zenpower`, `cpu_thermal`); disks and boards are ignored |

What the exporter exposes is what Portarr shows: tune the filesystems and interfaces with the exporter's own flags (`--collector.filesystem.*`, `--collector.netdev.*`); Portarr only leaves out the engines' mounts, virtual interfaces and the like, and keeps the 8 largest disks. The traffic is a best-effort sum of the physical cards.

**Debian and Ubuntu packages hide `/mnt` and `/media`** (their default `--collector.filesystem.mount-points-exclude` includes them): a data disk mounted there does not exist for Portarr. Set `ARGS="--collector.filesystem.mount-points-exclude=^/(dev|proc|run|sys|var/lib/docker/.+|var/lib/containers/storage/.+)($|/)"` in `/etc/default/prometheus-node-exporter` and restart the service.

A Kubernetes node is read at `http://<InternalIP>:<port>/metrics`, or through the API server's **pod proxy** (`/api/v1/namespaces/<namespace>/pods/<pod>:<port>/proxy/metrics`, with the cluster's token). The pod is the running node_exporter pod on that node, found by listing the pods of `kubernetes.nodeExporter.namespace` that match `selector` with the field selector `spec.nodeName` (listing pods is already allowed), and remembered per node (looked up again on a 404 or 503 and every 5 minutes). It needs `get` on `pods/proxy` in that namespace only: the node proxy (`nodes/proxy`) reaches any port of any node, kubelet included, and Portarr does not use it. A refused read (`http-403`) shows as "access refused" and the node keeps metrics-server's values.

## Formulas

`node_cpu_seconds_total` is cumulative (seconds since boot per cpu and mode: user, nice, system, idle, iowait, irq, softirq, steal; guest time is already inside user). A load exists only between two reads, *a* then *b*:

- per core *c*: Δtotal = Σ<sub>modes</sub>(b − a), **load<sub>c</sub> = 100 × (1 − Δidle / Δtotal)**;
- machine: **load = 100 × (1 − ΣΔidle / ΣΔtotal)** over the cores present in both reads, **I/O wait = 100 × ΣΔiowait / ΣΔtotal**.

The load includes I/O wait (and steal), like `top`'s 100 − `id` and Unraid's dashboard: a host stuck on its disks is busy. The first read of a machine, and a read whose counters went backwards (reboot, a CPU taken offline), have no CPU yet.

A cpu whose counters are all zero is left out of the core count and of the load: it has never run. That is how lxcfs lists, inside an LXC container (Proxmox, LXD, Incus), the host's cpus outside the container's set; its memory is its own, but the counters of its own cpus are the host's (everything every guest runs on them), and so are its load average and temperature. When the container names its Proxmox node as `host`, its CPU is read from the node instead (D-137, [proxmox.md](proxmox.md#an-lxc-declared-as-a-machine)).

Memory, from /proc/meminfo:

- **used = MemTotal − MemAvailable** (what `free` calls used: cannot be given back without swapping);
- **reclaimable = MemAvailable − MemFree** (cache the kernel gives back on demand);
- **free = MemFree**; used + reclaimable + free = total;
- **swap used = SwapTotal − SwapFree**.

`Buffers + Cached + SReclaimable` is not used for the ring: `Cached` includes tmpfs and shared memory (a RAM root filesystem, for instance), which are not reclaimable.

## The memory ring

Parts that sum to the total, like Unraid's legend:

| Part | Value |
|---|---|
| Containers / Pods | Sum of the running workloads' memory on the machine, as their connector measures it (Docker stats, metrics-server), capped by used |
| VMs (allocated) | On a hypervisor (D-59): the memory the guests report (their allocation), when it fits in what is left of used |
| System and apps | The rest of used: the host's own processes and kernel |
| VMs and system | Replaces the two above when the allocations exceed what is left of used: a VM only takes the host memory it has touched, so the split cannot be told |
| Cache (reclaimable) | MemAvailable − MemFree |
| Free | MemFree |

## Cadence and memory

Every machine is read every second (or at the `interval` its catalog entry gives, up to every 5 minutes, D-107), at most one read in flight per machine; a failing machine is retried after 1, 2, 4… up to 30 s, with its reason code (`unreachable`, `timeout`, `http-403`…) and its last values kept. Points are kept **in memory only**, 10 minutes per machine (D-54).

The browser gets the snapshot (`GET /api/v1/infrastructure`, `hostMetrics` per machine with its 10-minute history), then each read as it happens over **server-sent events**: `GET /api/v1/infrastructure/stream`, one `host` event per machine and second (the same object without history), a keep-alive comment every 15 s, `retry: 2000`. While the stream is open the snapshot is polled every 5 s (consumers, VMs); without it, every 2 s, and the snapshot's history still carries the 1 s points.

## Limits

- No authentication on node_exporter: restrict port 9100 to Portarr's host.
- `hostMetrics` belongs to an environment that is one machine: a Docker host, a `runtime: machine` host (D-126) or a Proxmox node (D-128); a cluster cannot carry it.
- Only the 8 largest data disks are shown (and a ZFS pool counts once); long history is Prometheus' job (V8).
