using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Portarr.Core.Catalog;
using Portarr.Core.Infrastructure;
using Portarr.Core.Workloads;
using Portarr.Test.Common;

namespace Portarr.Core.Test.Infrastructure;

/// <summary>The monitor that reads every host agent each second (D-72): per machine, never twice at once, backing off on failure.</summary>
public sealed class HostMetricsMonitorFixture
{
    private const string Catalog = """
        environments:
          - { id: server-1, docker: { url: "http://10.0.0.10:2375" }, hostMetrics: { nodeExporter: "http://10.0.0.10:9100/metrics" } }
          - { id: server-2, docker: { url: "http://10.0.0.11:2375" } }
        """;

    private static readonly DateTimeOffset Now = new(2026, 1, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly HostMachineKey Machine = new("server-1", "server-1");

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly IHostMetricsSource _source = Substitute.For<IHostMetricsSource>();
    private readonly IContainerCpuSource _containerCpu = Substitute.For<IContainerCpuSource>();
    private readonly IInfrastructureMonitor _infrastructure = Substitute.For<IInfrastructureMonitor>();
    private readonly ICatalogService _catalogService = Substitute.For<ICatalogService>();

    public HostMetricsMonitorFixture()
    {
        _source.Supports(Arg.Any<HostMetricsTarget>()).Returns(true);
        _source.TargetsOf(Arg.Any<CatalogEnvironment>(), Arg.Any<EnvironmentMetrics?>())
            .Returns(call => call.Arg<CatalogEnvironment>() is { } environment && environment.Declares("hostMetrics") ? [new HostMetricsTarget(environment, environment.Id, new Uri("http://10.0.0.10:9100/metrics"))] : []);
        _infrastructure.Current.Returns(new Dictionary<string, EnvironmentMetrics>());
        _containerCpu.Supports(Arg.Is<CatalogEnvironment>(e => e.Id == "hv")).Returns(true);
        UseCatalog(Catalog);
    }

    private const string GuestsCatalog = """
        environments:
          - { id: hv, docker: { url: "http://10.0.0.30:2375" } }
          - { id: ct-1, host: hv, docker: { url: "http://10.0.0.31:2375" }, hostMetrics: { nodeExporter: "http://10.0.0.31:9100/metrics" } }
        """;

    private static readonly HostMachineKey Guest = new("ct-1", "ct-1");

    [Fact]
    public async Task should_take_the_cpu_of_a_container_on_its_hypervisor_from_the_hypervisor_and_keep_the_rest_of_its_agent()
    {
        UseCatalog(GuestsCatalog);
        Answer(Reading(cpu: 80, usedBytes: 6_000));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns(new ContainerCpu(2, 0.5));
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        var view = monitor.Current[Guest];
        (view.Latest!.Cores, view.Latest.CpuPercent, view.Latest.IowaitPercent, view.Latest.CorePercents).Should().Be((2, 25.0, (double?)null, (IReadOnlyList<double>?)null), "inside an LXC node_exporter counts the host's work on the container's cpus");
        view.Latest.Memory.UsedBytes.Should().Be(6_000, "the memory lxcfs gives is the container's own");
        view.History.Should().ContainSingle().Which.CpuPercent.Should().Be(25);
        await _containerCpu.Received().ReadAsync(Arg.Is<CatalogEnvironment>(e => e.Id == "hv"), "ct-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task should_leave_a_vm_on_its_hypervisor_as_its_agent_reads_it()
    {
        UseCatalog(GuestsCatalog);
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns((ContainerCpu?)null);
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        var reading = monitor.Current[Guest].Latest!;
        (reading.Cores, reading.CpuPercent, reading.IowaitPercent).Should().Be((2, 12.0, 1.0), "a VM has its own kernel: its agent is right");
        reading.CorePercents.Should().Equal(12, 12);
    }

    [Fact]
    public async Task should_not_ask_a_hypervisor_about_a_machine_that_is_not_on_one()
    {
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current[Machine].Latest!.CpuPercent.Should().Be(12);
        await _containerCpu.DidNotReceive().ReadAsync(Arg.Any<CatalogEnvironment>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task should_show_no_cpu_rather_than_the_hosts_when_the_hypervisor_of_a_known_container_cannot_be_read()
    {
        UseCatalog(GuestsCatalog);
        Answer(Reading(cpu: 80, usedBytes: 6_000));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns(new ContainerCpu(2, 0.5));
        var monitor = Monitor();
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        _clock.Advance(TimeSpan.FromSeconds(1));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns<ContainerCpu?>(_ => throw new HttpRequestException("refused"));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        await _containerCpu.Received(2).ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>());
        var view = monitor.Current[Guest];
        view.Error.Should().BeNull("the agent itself answered");
        (view.Latest!.CpuPercent, view.Latest.CorePercents).Should().Be(((double?)null, (IReadOnlyList<double>?)null), "the 80 % node_exporter sees is the host's work");
        view.Latest.Memory.UsedBytes.Should().Be(6_000);
    }

    [Fact]
    public async Task should_show_no_cpu_for_a_stopped_container_rather_than_the_hosts()
    {
        UseCatalog(GuestsCatalog);
        Answer(Reading(cpu: 80, usedBytes: 6_000));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns(new ContainerCpu(2, null));
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        var reading = monitor.Current[Guest].Latest!;
        (reading.Cores, reading.CpuPercent).Should().Be((2, (double?)null));
    }

    [Fact]
    public async Task should_forget_a_container_once_its_host_is_no_longer_read_for_it()
    {
        UseCatalog(GuestsCatalog);
        Answer(Reading(cpu: 80, usedBytes: 6_000));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns(new ContainerCpu(2, 0.5));
        var monitor = Monitor();
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        _clock.Advance(TimeSpan.FromSeconds(1));
        _containerCpu.Supports(Arg.Any<CatalogEnvironment>()).Returns(false);
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        monitor.Current[Guest].Latest!.CpuPercent.Should().Be(80, "no connector reads the host any more");

        _clock.Advance(TimeSpan.FromSeconds(1));
        _containerCpu.Supports(Arg.Any<CatalogEnvironment>()).Returns(true);
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns<ContainerCpu?>(_ => throw new HttpRequestException("refused"));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current[Guest].Latest!.CpuPercent.Should().Be(80, "what the host said before it stopped being read is forgotten");
    }

    [Fact]
    public async Task should_keep_the_agents_cpu_when_the_hypervisor_never_said_the_machine_is_a_container()
    {
        UseCatalog(GuestsCatalog);
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        _containerCpu.ReadAsync(Arg.Any<CatalogEnvironment>(), "ct-1", Arg.Any<CancellationToken>()).Returns<ContainerCpu?>(_ => throw new HttpRequestException("refused"));
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current[Guest].Latest!.CpuPercent.Should().Be(12, "a VM is read right by its own agent: without the hypervisor nothing says it is a container");
    }

    [Fact]
    public async Task should_read_each_machine_that_declares_an_agent_and_keep_its_points()
    {
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Answer(Reading(cpu: 30, usedBytes: 7_000));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current.Keys.Should().Equal(Machine);
        var view = monitor.Current[Machine];
        view.Error.Should().BeNull();
        view.Latest!.CpuPercent.Should().Be(30);
        view.SampledAt.Should().Be(Now.AddSeconds(1));
        view.History.Select(p => (p.At, p.CpuPercent, p.MemoryUsedBytes)).Should().Equal((Now, 12.0, 6_000L), (Now.AddSeconds(1), 30.0, 7_000L));
    }

    [Fact]
    public async Task should_read_a_machine_less_often_when_its_target_asks_for_an_interval()
    {
        var interval = TimeSpan.FromSeconds(5);
        _source.TargetsOf(Arg.Any<CatalogEnvironment>(), Arg.Any<EnvironmentMetrics?>())
            .Returns(call => call.Arg<CatalogEnvironment>().Declares("hostMetrics") ? [new HostMetricsTarget(call.Arg<CatalogEnvironment>(), "server-1", new Uri("http://10.0.0.10:9100/metrics"), Interval: interval)] : []);
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        var first = Reads();
        _clock.Advance(TimeSpan.FromSeconds(1));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        _clock.Advance(TimeSpan.FromSeconds(3));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        var beforeDue = Reads();
        _clock.Advance(TimeSpan.FromSeconds(2));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        beforeDue.Should().Be(first, "four seconds into a five-second interval nothing is read");
        Reads().Should().Be(first + 1, "the next read is due after the interval");
        monitor.Current[Machine].Interval.Should().Be(interval, "the view says how often it is read");
    }

    [Fact]
    public async Task should_show_a_configuration_error_as_its_reason_without_reading_the_agent()
    {
        _source.GetConfigurationError(Arg.Any<HostMetricsTarget>()).Returns("token-missing");
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current[Machine].Error.Should().Be("token-missing");
        await _source.DidNotReceive().ReadAsync(Arg.Any<HostMetricsTarget>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task should_keep_the_last_reading_with_the_reason_when_the_agent_fails_and_back_off_before_asking_again()
    {
        var monitor = Monitor();
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        _clock.Advance(TimeSpan.FromSeconds(1));
        _source.ReadAsync(Arg.Any<HostMetricsTarget>(), Arg.Any<CancellationToken>()).Returns<HostReading>(_ => throw new HttpRequestException("refused", null, System.Net.HttpStatusCode.Forbidden));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        var failed = monitor.Current[Machine];
        failed.Error.Should().Be("http-403");
        failed.Latest!.CpuPercent.Should().Be(12, "the last good reading stays visible");
        failed.SampledAt.Should().Be(Now, "it says when that reading was taken");
        failed.History.Should().HaveCount(1);

        // First failure: asked again after one second; second failure: after two.
        var calls = Reads();
        _clock.Advance(TimeSpan.FromMilliseconds(500));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        Reads().Should().Be(calls, "still backing off");

        _clock.Advance(TimeSpan.FromMilliseconds(500));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        var afterSecondFailure = Reads();
        afterSecondFailure.Should().BeGreaterThan(calls);

        _clock.Advance(TimeSpan.FromSeconds(1));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        Reads().Should().Be(afterSecondFailure, "the back-off doubled");
        _clock.Advance(TimeSpan.FromSeconds(1));
        Answer(Reading(cpu: 40, usedBytes: 8_000));
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        monitor.Current[Machine].Error.Should().BeNull("a good reading ends the back-off");
    }

    [Fact]
    public async Task should_forget_a_machine_that_no_longer_declares_an_agent()
    {
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        var monitor = Monitor();
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        monitor.Current.Should().ContainKey(Machine);

        UseCatalog("environments:\n  - { id: server-1, docker: { url: \"http://10.0.0.10:2375\" } }\n");
        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current.Should().BeEmpty();
    }

    [Fact]
    public async Task should_read_nothing_of_a_machine_no_connector_supports()
    {
        _source.Supports(Arg.Any<HostMetricsTarget>()).Returns(false);
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current.Should().BeEmpty();
        await _source.DidNotReceive().ReadAsync(Arg.Any<HostMetricsTarget>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task should_stream_each_new_reading_without_its_history()
    {
        Answer(Reading(cpu: 12, usedBytes: 6_000));
        var monitor = Monitor();
        await using var stream = monitor.WatchAsync(TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);

        // The first MoveNextAsync runs the iterator up to its first wait: the subscription exists when the sample is taken.
        var next = stream.MoveNextAsync();
        await monitor.SampleAsync(TestContext.Current.CancellationToken);
        var arrived = await next.AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        arrived.Should().BeTrue();
        var streamed = stream.Current;
        streamed.Key.Should().Be(Machine);
        streamed.Latest!.CpuPercent.Should().Be(12);
        streamed.History.Should().BeEmpty("the stream carries the reading, the snapshot carries the history");
    }

    [Fact]
    public async Task should_show_a_target_a_source_will_not_read_as_a_reason_not_as_a_missing_card()
    {
        UseCatalog("environments: [{ id: cluster, kubernetes: { server: \"https://10.0.0.20:6443\" } }]");
        _source.TargetsOf(Arg.Any<CatalogEnvironment>(), Arg.Any<EnvironmentMetrics?>())
            .Returns(call => [new HostMetricsTarget(call.Arg<CatalogEnvironment>(), "looped", null, null, ReasonCodes.InvalidAddress)]);
        var monitor = Monitor();

        await monitor.SampleAsync(TestContext.Current.CancellationToken);

        monitor.Current[new HostMachineKey("cluster", "looped")].Error.Should().Be(ReasonCodes.InvalidAddress);
        await _source.DidNotReceive().ReadAsync(Arg.Any<HostMetricsTarget>(), Arg.Any<CancellationToken>());
    }

    private int Reads() => _source.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IHostMetricsSource.ReadAsync));

    private static HostReading Reading(double cpu, long usedBytes) =>
        new(2, cpu, 1, [cpu, cpu], new HostMemory(16_000, 16_000 - usedBytes, 4_000, 2_000, 1_000, 1_000), 0.5, null);

    private void Answer(HostReading reading) =>
        _source.ReadAsync(Arg.Any<HostMetricsTarget>(), Arg.Any<CancellationToken>()).Returns(reading);

    private void UseCatalog(string yaml)
    {
        var parsed = TestCatalog.Parse(yaml);
        parsed.Errors.Should().BeEmpty();
        _catalogService.Current.Returns(new CatalogState(parsed.Catalog, "/config/catalog.yaml", true, [], Now));
    }

    private HostMetricsMonitor Monitor() => new(_catalogService, _infrastructure, [_source], [_containerCpu], _clock, NullLogger<HostMetricsMonitor>.Instance);
}
