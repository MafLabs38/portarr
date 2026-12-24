using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using Portarr.Core.Catalog;

namespace Portarr.Providers.Docker.Test;

/// <summary>Containers that an engine lists by image id get the name of their image from the list of images, when the engine (or the socket proxy before it) allows that list. A small local engine answers: no Docker needed.</summary>
public sealed class DockerImageNamesFixture : IDisposable
{
    private const string Containers = """
        [ { "Id": "c1", "Names": ["/sonarr"], "Image": "sha256:1", "ImageID": "sha256:1", "State": "running", "Status": "Up 1 hour", "Created": 1700000000 },
          { "Id": "c2", "Names": ["/proxy"], "Image": "example/proxy:2", "ImageID": "sha256:2", "State": "running", "Status": "Up 1 hour", "Created": 1700000000 } ]
        """;

    private const string Images = """[ { "Id": "sha256:1", "RepoTags": ["lscr.io/linuxserver/sonarr:4.0.9"], "RepoDigests": ["lscr.io/linuxserver/sonarr@sha256:aa"] }, { "Id": "sha256:2", "RepoTags": ["example/proxy:2"] } ]""";

    private readonly HttpListener _engine = new();
    private readonly DockerHttpClientFactory _clients = new();
    private readonly FakeTimeProvider _time = new();
    private readonly CatalogEnvironment _environment;
    private readonly Task _serving;
    private int _imageLists;

    /// <summary>What the engine answers to the list of images: 200 with the list, or 403 as a socket proxy that does not allow it.</summary>
    private volatile bool _imagesAllowed = true;

    public DockerImageNamesFixture()
    {
        var port = FreePort();
        _engine.Prefixes.Add($"http://127.0.0.1:{port}/");
        _engine.Start();
        _environment = DockerEnvironments.With("e", "E", new DockerEndpoint(new Uri($"http://127.0.0.1:{port}")));
        _serving = Task.Run(ServeAsync);
    }

    public void Dispose()
    {
        _engine.Stop();
        _engine.Close();
        _clients.Dispose();
    }

    private static int FreePort()
    {
        using var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task ServeAsync()
    {
        while (_engine.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _engine.GetContextAsync();
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }
            var path = context.Request.Url!.AbsolutePath;
            var images = path.EndsWith("/images/json", StringComparison.Ordinal);
            if (images)
            {
                _ = Interlocked.Increment(ref _imageLists);
            }
            var refused = images && !_imagesAllowed;
            var body = Encoding.UTF8.GetBytes(refused ? "Forbidden" : images ? Images : Containers);
            context.Response.StatusCode = refused ? 403 : 200;
            context.Response.ContentType = refused ? "text/plain" : "application/json";
            await context.Response.OutputStream.WriteAsync(body);
            context.Response.Close();
        }
    }

    [Fact]
    public async Task should_show_the_name_of_an_image_listed_by_id_and_ask_for_the_images_once_for_a_while()
    {
        var source = new DockerWorkloadSource(_clients, _time);

        var first = await source.ListAsync(_environment, TestContext.Current.CancellationToken);
        _ = await source.ListAsync(_environment, TestContext.Current.CancellationToken);

        first.Single(workload => workload.Name == "sonarr").Image.Should().Be("lscr.io/linuxserver/sonarr:4.0.9");
        first.Single(workload => workload.Name == "proxy").Image.Should().Be("example/proxy:2");
        _imageLists.Should().Be(1, "the containers are listed every few seconds: the images are not");

        _time.Advance(TimeSpan.FromMinutes(6));
        _ = await source.ListAsync(_environment, TestContext.Current.CancellationToken);
        _imageLists.Should().Be(2, "a name may change (a tag moved): it is read again after a while");
    }

    [Fact]
    public async Task should_keep_the_image_id_when_the_list_of_images_is_not_allowed_and_not_ask_at_every_pass()
    {
        _imagesAllowed = false;
        var source = new DockerWorkloadSource(_clients, _time);

        var listed = await source.ListAsync(_environment, TestContext.Current.CancellationToken);
        _ = await source.ListAsync(_environment, TestContext.Current.CancellationToken);

        listed.Should().HaveCount(2, "the containers are listed all the same");
        listed.Single(workload => workload.Name == "sonarr").Image.Should().Be("sha256:1");
        _imageLists.Should().Be(1);

        // The operator allows the list on the proxy: the names come at the next reading, with nothing to restart
        _imagesAllowed = true;
        _time.Advance(TimeSpan.FromMinutes(6));
        (await source.ListAsync(_environment, TestContext.Current.CancellationToken)).Single(workload => workload.Name == "sonarr").Image.Should().Be("lscr.io/linuxserver/sonarr:4.0.9");
    }
}
