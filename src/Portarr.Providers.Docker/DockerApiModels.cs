using System.Text.Json.Serialization;

namespace Portarr.Providers.Docker;

// Subset of the Docker Engine API responses Portarr reads.

internal sealed record ContainerSummary(
    [property: JsonPropertyName("Id")] string Id,
    [property: JsonPropertyName("Names")] IReadOnlyList<string> Names,
    [property: JsonPropertyName("Image")] string Image,
    [property: JsonPropertyName("State")] string State,
    [property: JsonPropertyName("Status")] string Status,
    [property: JsonPropertyName("Created")] long Created,
    [property: JsonPropertyName("Labels")] IReadOnlyDictionary<string, string>? Labels,
    [property: JsonPropertyName("Ports")] IReadOnlyList<ContainerPort>? Ports = null,
    [property: JsonPropertyName("Mounts")] IReadOnlyList<ContainerMount>? Mounts = null,
    [property: JsonPropertyName("ImageID")] string? ImageId = null);

/// <summary>An image of the host as <c>GET /images/json</c> lists it: the names it is known by. An image pulled by digest has no tag; one that lost its tag to a newer pull has <c>&lt;none&gt;:&lt;none&gt;</c>.</summary>
internal sealed record ImageSummary(
    [property: JsonPropertyName("Id")] string Id,
    [property: JsonPropertyName("RepoTags")] IReadOnlyList<string>? RepoTags = null,
    [property: JsonPropertyName("RepoDigests")] IReadOnlyList<string>? RepoDigests = null);

/// <summary>A mount of a listed container: <c>Type</c> bind, volume, tmpfs…; <c>Name</c> is set for volumes.</summary>
internal sealed record ContainerMount(
    [property: JsonPropertyName("Type")] string? Type,
    [property: JsonPropertyName("Name")] string? Name,
    [property: JsonPropertyName("Source")] string? Source,
    [property: JsonPropertyName("Destination")] string? Destination);

internal sealed record ContainerPort(
    [property: JsonPropertyName("IP")] string? Ip,
    [property: JsonPropertyName("PrivatePort")] int PrivatePort,
    [property: JsonPropertyName("PublicPort")] int? PublicPort,
    [property: JsonPropertyName("Type")] string Type);

internal sealed record ContainerInspect(
    [property: JsonPropertyName("Id")] string Id,
    [property: JsonPropertyName("Config")] ContainerConfig Config,
    [property: JsonPropertyName("HostConfig")] ContainerHostConfig? HostConfig = null);

/// <summary>How a container was created that matters to the GPU (D-120): its runtime and its device requests (<c>--gpus</c>).</summary>
internal sealed record ContainerHostConfig(
    [property: JsonPropertyName("Runtime")] string? Runtime,
    [property: JsonPropertyName("DeviceRequests")] IReadOnlyList<DeviceRequest>? DeviceRequests);

internal sealed record DeviceRequest(
    [property: JsonPropertyName("Driver")] string? Driver,
    [property: JsonPropertyName("Capabilities")] IReadOnlyList<IReadOnlyList<string>>? Capabilities);

internal sealed record ContainerConfig([property: JsonPropertyName("Tty")] bool Tty);

internal sealed record ContainerStats(
    [property: JsonPropertyName("cpu_stats")] CpuStats CpuStats,
    [property: JsonPropertyName("precpu_stats")] CpuStats PreCpuStats,
    [property: JsonPropertyName("memory_stats")] MemoryStats MemoryStats);

internal sealed record CpuStats(
    [property: JsonPropertyName("cpu_usage")] CpuUsage CpuUsage,
    [property: JsonPropertyName("system_cpu_usage")] ulong? SystemCpuUsage,
    [property: JsonPropertyName("online_cpus")] int? OnlineCpus);

internal sealed record CpuUsage([property: JsonPropertyName("total_usage")] ulong TotalUsage);

internal sealed record MemoryStats(
    [property: JsonPropertyName("usage")] long? Usage,
    [property: JsonPropertyName("limit")] long? Limit,
    [property: JsonPropertyName("stats")] IReadOnlyDictionary<string, long>? Stats);

/// <summary>Subset of <c>GET /info</c>: the host's capacity (a socket proxy needs <c>INFO=1</c>).</summary>
internal sealed record DockerInfo(
    [property: JsonPropertyName("NCPU")] int? NCpu,
    [property: JsonPropertyName("MemTotal")] long? MemTotal);

[JsonSerializable(typeof(DockerInfo))]
[JsonSerializable(typeof(List<ContainerSummary>))]
[JsonSerializable(typeof(List<ImageSummary>))]
[JsonSerializable(typeof(ContainerInspect))]
[JsonSerializable(typeof(ContainerStats))]
internal sealed partial class DockerJsonContext : JsonSerializerContext;
