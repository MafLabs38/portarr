using AwesomeAssertions;
using Portarr.Core.Catalog;
using Portarr.Core.Infrastructure;
using Xunit;

namespace Portarr.Test.Common.Contracts;

/// <summary>
/// A hypervisor connector wired to a tool that serves one running container: the source under test, the hypervisor it reads, an
/// environment it does not, the machine id of that container, how to make the tool fail (null for a real hypervisor) and the
/// methods it saw (null when they cannot be observed).
/// </summary>
public sealed record ContainerCpuSourceHarness(
    IContainerCpuSource Source,
    CatalogEnvironment Host,
    CatalogEnvironment Unsupported,
    string ContainerId,
    Action<ToolFault>? Fail = null,
    Func<IReadOnlyList<HttpMethod>>? Methods = null);

/// <summary>
/// The contract of the container CPU capability (<see cref="IContainerCpuSource"/>, D-137), run against every hypervisor connector
/// that declares it (Proxmox): a container's cores and use, nothing for a machine that is not one of its containers, read only,
/// and a failure that is not "not a container". A connector joins by inheriting this class (CLAUDE.md rule 8).
/// </summary>
public abstract class ContainerCpuSourceContract
{
    /// <summary>Wires the connector to a tool that serves one running container.</summary>
    protected abstract ContainerCpuSourceHarness Arrange();

    [Fact]
    public void should_read_the_hypervisor_it_is_wired_to_and_no_other()
    {
        var harness = Arrange();

        harness.Source.Supports(harness.Host).Should().BeTrue();
        harness.Source.Supports(harness.Unsupported).Should().BeFalse();
    }

    [Fact]
    public async Task should_give_a_running_container_its_cores_and_a_use_within_them()
    {
        var harness = Arrange();

        var cpu = await harness.Source.ReadAsync(harness.Host, harness.ContainerId, TestContext.Current.CancellationToken);

        cpu.Should().NotBeNull();
        cpu!.Cores.Should().BePositive();
        cpu.CpuCores.Should().NotBeNull().And.BeInRange(0, cpu.Cores);
    }

    [Fact]
    public async Task should_give_nothing_for_a_machine_that_is_not_one_of_its_containers()
    {
        var harness = Arrange();

        var cpu = await harness.Source.ReadAsync(harness.Host, "not-" + harness.ContainerId, TestContext.Current.CancellationToken);

        cpu.Should().BeNull();
    }

    [Fact]
    public async Task should_only_read_the_tool()
    {
        var harness = Arrange();
        if (harness.Methods is null)
        {
            return; // the requests of this tool cannot be observed
        }

        await harness.Source.ReadAsync(harness.Host, harness.ContainerId, TestContext.Current.CancellationToken);

        harness.Methods().Should().NotBeEmpty().And.AllSatisfy(method => method.Should().Be(HttpMethod.Get));
    }

    [Fact]
    public async Task should_fail_rather_than_say_not_a_container_when_the_tool_cannot_be_reached()
    {
        var harness = Arrange();
        if (harness.Fail is null)
        {
            return; // a real hypervisor cannot be made to fail
        }

        harness.Fail(ToolFault.Unreachable);
        var read = () => harness.Source.ReadAsync(harness.Host, harness.ContainerId, TestContext.Current.CancellationToken);

        await read.Should().ThrowAsync<Exception>();
    }
}
