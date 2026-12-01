using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Portarr.Core.Accounts;
using Portarr.Mcp.OAuth;

namespace Portarr.Mcp.Test;

/// <summary>
/// A valid token with no linked account writes one activity line per subject and per ten minutes (D-136): a client retries,
/// and the activity log is capped, so the retries must not push the other lines out.
/// </summary>
public sealed class UnlinkedIdentityLogFixture
{
    private readonly IAuthAuditLog _audit = Substitute.For<IAuthAuditLog>();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly UnlinkedIdentityLog _log;

    public UnlinkedIdentityLogFixture()
    {
        _log = new UnlinkedIdentityLog(_audit, _clock, NullLogger<UnlinkedIdentityLog>.Instance);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task should_write_one_line_per_subject_and_ten_minutes()
    {
        await _log.RecordAsync("subject-a", "someone", "10.0.0.10", Token);
        _clock.Advance(TimeSpan.FromMinutes(9));
        await _log.RecordAsync("subject-a", "someone", "10.0.0.10", Token);
        await _log.RecordAsync("subject-b", null, "10.0.0.10", Token);
        _clock.Advance(TimeSpan.FromMinutes(1));
        await _log.RecordAsync("subject-a", "someone", "10.0.0.10", Token);

        await _audit.Received(2).AppendAsync("mcp.oauth-unlinked", "someone", "subject-a", Arg.Any<string?>(), "10.0.0.10", Arg.Any<CancellationToken>());
        await _audit.Received(1).AppendAsync("mcp.oauth-unlinked", "-", "subject-b", Arg.Any<string?>(), "10.0.0.10", Arg.Any<CancellationToken>());
    }
}
