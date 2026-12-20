using Portarr.Core.Catalog;

namespace Portarr.Core.Infrastructure;

/// <summary>
/// Capability of a hypervisor connector that measures, from the host, the CPU of a container that shares the host's kernel (a
/// Proxmox LXC). Inside such a container, lxcfs gives node_exporter the host's counters of the container's cpus, that is what every
/// guest runs on them, not what the container uses: the host's own count of the container is the only true one. A VM has a kernel
/// of its own and is never one of these.
/// </summary>
public interface IContainerCpuSource
{
    /// <summary>Whether this connector reads the hypervisor environment <paramref name="host"/>.</summary>
    bool Supports(CatalogEnvironment host);

    /// <summary>
    /// The CPU of the machine <paramref name="machineId"/> when it is one of <paramref name="host"/>'s containers; null when it is
    /// not (a VM, or a container the host does not know by that name). Throws when the host cannot be read.
    /// </summary>
    Task<ContainerCpu?> ReadAsync(CatalogEnvironment host, string machineId, CancellationToken cancellationToken);
}

/// <summary>
/// A container's CPU as its host counts it: <c>Cores</c> the cores it may use (its limit), <c>CpuCores</c> the cores it uses, null
/// while it is stopped or not measured yet.
/// </summary>
public sealed record ContainerCpu(double Cores, double? CpuCores);
