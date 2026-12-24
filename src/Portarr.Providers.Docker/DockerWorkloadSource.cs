using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Portarr.Core.Catalog;
using Portarr.Core.Workloads;

namespace Portarr.Providers.Docker;

/// <summary>
/// Reads containers, their usage and their logs from the Docker Engine API. Only GET requests:
/// it works behind a docker-socket-proxy that allows <c>CONTAINERS=1</c> and denies writes.
/// </summary>
public sealed partial class DockerWorkloadSource : IWorkloadSource
{
    /// <summary>How long the names of the images of a host are kept, and how long a host that refuses to list them is left alone.</summary>
    private static readonly TimeSpan ImageNamesKept = TimeSpan.FromMinutes(5);

    private readonly DockerHttpClientFactory _clients;
    private readonly TimeProvider _time;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ImageNames> _imageNames = new(StringComparer.Ordinal);

    public DockerWorkloadSource(DockerHttpClientFactory clients, TimeProvider? time = null)
    {
        _clients = clients;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The names of the images of one host, by image id, and when they were asked for (an empty answer of a host that does not allow the list included).</summary>
    private sealed record ImageNames(DateTimeOffset ReadAt, IReadOnlyDictionary<string, string> ById);

    public bool Supports(CatalogEnvironment environment)
    {
        return environment.Docker() is not null;
    }

    public async Task<IReadOnlyList<Workload>> ListAsync(CatalogEnvironment environment, CancellationToken cancellationToken)
    {
        using var timeout = Timeout(TimeSpan.FromSeconds(10), cancellationToken);
        var containers = await Client(environment).GetFromJsonAsync("containers/json?all=true", DockerJsonContext.Default.ListContainerSummary, timeout.Token);

        var listed = containers ?? [];
        var names = await ImageNamesAsync(environment, listed, timeout.Token);
        return listed.Select(container => DockerMapper.ToWorkload(environment.Id, container, names)).ToList();
    }

    /// <summary>
    /// The names of the images that containers are listed by id for (<c>GET /images/json</c>). Optional: a socket proxy that does not allow the list of images (<c>IMAGES=1</c>) answers 403, and the
    /// containers then keep their image id. Asked only when a container needs it, and again only when a container shows an id that the last answer did not have or after a while.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, string>?> ImageNamesAsync(CatalogEnvironment environment, List<ContainerSummary> containers, CancellationToken cancellationToken)
    {
        var wanted = containers.Where(DockerMapper.IsListedByImageId).Select(container => container.ImageId ?? container.Image).ToHashSet(StringComparer.Ordinal);
        if (wanted.Count == 0)
        {
            return null;
        }
        var now = _time.GetUtcNow();
        if (_imageNames.TryGetValue(environment.Id, out var kept) && now - kept.ReadAt < ImageNamesKept && wanted.All(kept.ById.ContainsKey))
        {
            return kept.ById;
        }
        var read = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            using var response = await Client(environment).GetAsync("images/json", cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var images = await response.Content.ReadFromJsonAsync(DockerJsonContext.Default.ListImageSummary, cancellationToken) ?? [];
                foreach (var image in images)
                {
                    // An image the host has no name for keeps its id, and is remembered as such: it is not asked for again at every pass
                    read[image.Id] = DockerMapper.NameOf(image) ?? image.Id;
                }
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException)
        {
            // The names are a comfort: the containers are listed without them
        }
        // An id that the host did not list (the list is refused, or the image was removed while its container runs) is remembered too
        foreach (var id in wanted.Where(id => !read.ContainsKey(id)))
        {
            read[id] = id;
        }
        _imageNames[environment.Id] = new ImageNames(now, read);
        return read;
    }

    public async Task<WorkloadUsage?> GetUsageAsync(CatalogEnvironment environment, string workloadName, CancellationToken cancellationToken)
    {
        // stream=false waits for two samples (about a second) so the CPU delta is meaningful.
        using var timeout = Timeout(TimeSpan.FromSeconds(10), cancellationToken);
        using var response = await Client(environment).GetAsync($"containers/{ValidName(workloadName)}/stats?stream=false", timeout.Token);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var stats = await response.Content.ReadFromJsonAsync(DockerJsonContext.Default.ContainerStats, timeout.Token);

        return stats is null ? null : DockerMapper.ToUsage(stats);
    }

    public async Task<ILogStream?> OpenLogsAsync(CatalogEnvironment environment, string workloadName, int tail, bool follow, CancellationToken cancellationToken)
    {
        var name = ValidName(workloadName);
        var client = Client(environment);

        // Inspect and the response headers must come quickly; only the body may stay open.
        using var opening = Timeout(TimeSpan.FromSeconds(10), cancellationToken);
        using var inspectResponse = await client.GetAsync($"containers/{name}/json", opening.Token);
        if (inspectResponse.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        inspectResponse.EnsureSuccessStatusCode();
        var inspect = await inspectResponse.Content.ReadFromJsonAsync(DockerJsonContext.Default.ContainerInspect, opening.Token)
            ?? throw new InvalidOperationException($"Empty inspect response for {name}.");

        var query = $"containers/{name}/logs?stdout=true&stderr=true&timestamps=true&tail={Math.Clamp(tail, 0, 5000)}&follow={(follow ? "true" : "false")}";
        var response = await client.GetAsync(query, HttpCompletionOption.ResponseHeadersRead, opening.Token);
        try
        {
            response.EnsureSuccessStatusCode();
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return new DockerLogStream(response, stream, inspect.Config.Tty);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    private sealed class DockerLogStream : ILogStream
    {
        private readonly HttpResponseMessage _response;
        private readonly Stream _stream;
        private readonly bool _tty;

        public DockerLogStream(HttpResponseMessage response, Stream stream, bool tty)
        {
            _response = response;
            _stream = stream;
            _tty = tty;
        }

        public IAsyncEnumerable<LogLine> ReadAsync(CancellationToken cancellationToken)
        {
            return DockerLogReader.ReadAsync(_stream, _tty, cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            await _stream.DisposeAsync();
            _response.Dispose();
        }
    }

    private static CancellationTokenSource Timeout(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        source.CancelAfter(timeout);
        return source;
    }

    /// <summary>Container names go into URL paths: only Docker's own name characters are accepted.</summary>
    private static string ValidName(string name)
    {
        return ContainerNamePattern().IsMatch(name)
            ? name
            : throw new ArgumentException($"'{name}' is not a valid container name.", nameof(name));
    }

    [GeneratedRegex("^[a-zA-Z0-9][a-zA-Z0-9_.-]{0,254}$")]
    private static partial Regex ContainerNamePattern();

    private HttpClient Client(CatalogEnvironment environment)
    {
        return _clients.Get(environment.Docker() ?? throw new InvalidOperationException($"Environment {environment.Id} has no Docker endpoint."));
    }
}
