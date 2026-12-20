using Portarr.Core.Catalog;
using Portarr.Core.Infrastructure;
using Portarr.Core.Workloads;

namespace Portarr.Providers.Proxmox;

/// <summary>
/// The LXC containers of a Proxmox node as workloads, and the node as one machine (D-128). Only GET requests, with a token that
/// should hold the <c>PVEAuditor</c> role. An LXC has no kernel of its own: like a Docker container it is a consumer of the host.
/// The node also gives the CPU of a container that the catalog declares as a machine on it (<see cref="IContainerCpuSource"/>).
/// </summary>
public sealed class ProxmoxSource : IWorkloadSource, IInfrastructureSource, IContainerCpuSource
{
    /// <summary>What a Proxmox node is called on the dashboard.</summary>
    public const string MachineKind = "proxmox-node";

    /// <summary>What an LXC container runs, for the Image of its workload: not an image reference (it holds a space), so the maintenance pass and the icons skip it, as they do Cloudflare's.</summary>
    public const string ContainerKind = "Proxmox LXC";

    private readonly ProxmoxClient _client;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private readonly Dictionary<ProxmoxEndpoint, (DateTimeOffset At, IReadOnlyList<ProxmoxGuest> Guests)> _containers = [];

    public ProxmoxSource(ProxmoxClient client, TimeProvider timeProvider)
    {
        _client = client;
        _timeProvider = timeProvider;
    }

    public bool SupportsLogs => false;

    public TimeSpan Interval => TimeSpan.FromSeconds(5);

    public bool Supports(CatalogEnvironment environment)
    {
        return environment.Proxmox() is not null;
    }

    public string? GetConfigurationError(CatalogEnvironment environment) => _client.GetConfigurationError(environment);

    public async Task<IReadOnlyList<Workload>> ListAsync(CatalogEnvironment environment, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(environment);
        var guests = await _client.ListContainersAsync(endpoint, cancellationToken);
        return guests.Select(guest => ProxmoxMapper.ToWorkload(environment.Id, endpoint.Node, guest, _timeProvider.GetUtcNow())).ToList();
    }

    public async Task<WorkloadUsage?> GetUsageAsync(CatalogEnvironment environment, string workloadName, CancellationToken cancellationToken)
    {
        var guests = await _client.ListContainersAsync(Endpoint(environment), cancellationToken);
        return guests.FirstOrDefault(g => g.Name == workloadName && g.Status == "running") is { } guest ? ProxmoxMapper.ToUsage(guest) : null;
    }

    public Task<ILogStream?> OpenLogsAsync(CatalogEnvironment environment, string workloadName, int tail, bool follow, CancellationToken cancellationToken)
    {
        return Task.FromResult<ILogStream?>(null);
    }

    public async Task<InfrastructureSample> SampleAsync(CatalogEnvironment environment, IReadOnlyList<Workload> workloads, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(environment);
        var node = await _client.GetNodeAsync(endpoint, cancellationToken);
        var guests = await _client.ListContainersAsync(endpoint, cancellationToken);
        Remember(endpoint, guests);

        var known = workloads.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
        var usage = guests
            .Where(g => g.Status == "running" && known.Contains(g.VmId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
            .Select(g => new WorkloadUsageSample(g.VmId.ToString(System.Globalization.CultureInfo.InvariantCulture), g.CpuCores, g.MemoryBytes))
            .ToList();
        return new InfrastructureSample([ProxmoxMapper.ToMachine(environment, node)], usage);
    }

    /// <summary>
    /// The CPU of the LXC container whose Proxmox name is <paramref name="machineId"/> (case ignored): its cores and its use of them,
    /// as the node counts its cgroup. Null when the node has no container by that name, or more than one (a VM is not in the list).
    /// The node's list is read at most every <see cref="Interval"/>: Proxmox itself refreshes these figures every few seconds.
    /// </summary>
    public async Task<ContainerCpu?> ReadAsync(CatalogEnvironment host, string machineId, CancellationToken cancellationToken)
    {
        var endpoint = Endpoint(host);
        IReadOnlyList<ProxmoxGuest>? guests;
        lock (_lock)
        {
            guests = _containers.TryGetValue(endpoint, out var cached) && _timeProvider.GetUtcNow() - cached.At < Interval ? cached.Guests : null;
        }

        if (guests is null)
        {
            guests = await _client.ListContainersAsync(endpoint, cancellationToken);
            Remember(endpoint, guests);
        }

        var matches = guests.Where(g => string.Equals(g.Name, machineId, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (matches is not [var guest])
        {
            return null;
        }

        return new ContainerCpu(guest.Cpus, guest.Status == "running" ? guest.CpuCores : null);
    }

    private void Remember(ProxmoxEndpoint endpoint, IReadOnlyList<ProxmoxGuest> guests)
    {
        lock (_lock)
        {
            _containers[endpoint] = (_timeProvider.GetUtcNow(), guests);
        }
    }

    private static ProxmoxEndpoint Endpoint(CatalogEnvironment environment)
    {
        return environment.Proxmox() ?? throw new InvalidOperationException($"Environment {environment.Id} has no Proxmox node.");
    }
}
