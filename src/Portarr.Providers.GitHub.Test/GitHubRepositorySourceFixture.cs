using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Portarr.Core.Catalog;
using Portarr.Core.Maintenance;

namespace Portarr.Providers.GitHub.Test;

/// <summary>The GitHub connector (D-64): GET only, filters, security features on or off, conditional requests.</summary>
public sealed class GitHubRepositorySourceFixture
{
    private const string Api = "https://api.github.com";

    private static readonly GitHubSource Source = new(["example"], "GH_TOKEN", 6, [], ["example/test-*"], false, false);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 1, 31, 12, 0, 0, TimeSpan.Zero));
    private readonly List<HttpRequestMessage> _requests = [];
    private readonly Dictionary<string, Answer> _answers = [];
    private readonly Dictionary<string, string?> _configuration = new() { ["GH_TOKEN"] = "test-token" };

    public GitHubRepositorySourceFixture()
    {
        Ok("/user", """{ "login": "someone" }""");
        Ok("/users/example", """{ "login": "example", "type": "Organization" }""");
        Ok("/orgs/example/repos?type=all&sort=pushed&per_page=100", $"[{Repo("shop", "2026-01-20T00:00:00Z")}, {Repo("old", "2025-01-01T00:00:00Z")}, {Repo("archived", "2026-01-20T00:00:00Z", archived: true)}, {Repo("fork", "2026-01-20T00:00:00Z", fork: true)}, {Repo("test-x", "2026-01-20T00:00:00Z")}]");
        Ok("/repos/example/shop/dependabot/alerts?state=open&per_page=100", """[{ "security_advisory": { "severity": "critical" } }, { "security_advisory": { "severity": "medium" } }]""");
        _answers["/repos/example/shop/code-scanning/alerts?state=open&per_page=100"] = new(HttpStatusCode.NotFound, """{ "message": "no analysis found" }""");
        _answers["/repos/example/shop/secret-scanning/alerts?state=open&per_page=100&hide_secret=true"] = new(HttpStatusCode.NotFound, """{ "message": "Secret scanning is disabled on this repository." }""");
        Ok("/repos/example/shop/tags?per_page=1", """[{ "name": "v1.2.0" }]""");
        Ok("/repos/example/shop/pulls?state=open&per_page=100", """[{ "user": { "login": "dependabot[bot]" } }, { "user": { "login": "someone" } }]""");
        Ok("/repos/example/shop/actions/runs?branch=main&event=push&per_page=20&exclude_pull_requests=true", """{ "workflow_runs": [{ "name": "CI", "status": "completed", "conclusion": "failure", "html_url": "https://github.com/example/shop/actions/runs/1" }] }""");
    }

    [Fact]
    public async Task should_scan_the_active_repositories_of_an_owner_with_get_requests_and_a_bearer_token()
    {
        var repositories = await Subject().ScanAsync(Source, TestContext.Current.CancellationToken);

        var shop = repositories.Should().ContainSingle("old, archived, forked and excluded repositories are filtered out").Subject;
        shop.Dependabot.State.Should().Be(ScanningState.On);
        shop.Dependabot.Counts.Should().Be(new AlertCounts(1, 0, 1, 0, 0));
        shop.CodeScanning.State.Should().Be(ScanningState.Off, "no analysis means code scanning was never set up");
        shop.SecretScanning.State.Should().Be(ScanningState.Off);
        shop.Release.Should().Be(new ReleaseInfo("v1.2.0", null, null, true));
        shop.DependabotPullRequests.Should().Be(1);
        shop.Ci!.Failed.Should().BeTrue();
        _requests.Should().AllSatisfy(r =>
        {
            r.Method.Should().Be(HttpMethod.Get);
            r.Headers.Authorization!.ToString().Should().Be("Bearer test-token");
        });
    }

    [Fact]
    public async Task should_describe_each_dependabot_alert_with_its_package_and_the_version_that_mends_it()
    {
        _answers["/repos/example/shop/dependabot/alerts?state=open&per_page=100"] = new(HttpStatusCode.OK, """
            [
              { "number": 7, "html_url": "https://github.com/example/shop/security/dependabot/7", "created_at": "2026-01-10T08:00:00Z",
                "dependency": { "package": { "ecosystem": "npm", "name": "lodash" }, "manifest_path": "package-lock.json" },
                "security_advisory": { "severity": "high", "ghsa_id": "GHSA-xxxx-yyyy-zzzz", "cve_id": "CVE-2026-0001", "summary": "Prototype pollution in lodash" },
                "security_vulnerability": { "package": { "ecosystem": "npm", "name": "lodash" }, "vulnerable_version_range": "< 4.17.21", "first_patched_version": { "identifier": "4.17.21" } } },
              { "number": 8, "html_url": "javascript:alert(1)", "dependency": { "package": { "ecosystem": "pip", "name": "requests" } },
                "security_advisory": { "severity": "critical", "ghsa_id": "GHSA-aaaa-bbbb-cccc", "summary": "Something worse" } }
            ]
            """);

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;

        shop.Dependabot.Alerts.Select(a => a.Id).Should().Equal(["8", "7"], "the worst alert comes first");
        var lodash = shop.Dependabot.Alerts[1];
        lodash.Should().Be(new AlertDetail(
            "dependabot", "7", "high", "Prototype pollution in lodash", "lodash", "npm", "< 4.17.21", "4.17.21",
            "GHSA-xxxx-yyyy-zzzz", "CVE-2026-0001", "package-lock.json", new Uri("https://github.com/example/shop/security/dependabot/7"),
            new DateTimeOffset(2026, 1, 10, 8, 0, 0, TimeSpan.Zero)));
        shop.Dependabot.Alerts[0].Url.Should().BeNull("only an https link is kept");
        shop.Dependabot.Alerts[0].FixedVersion.Should().BeNull("a flaw nobody fixed yet says so");
    }

    [Fact]
    public async Task should_keep_the_place_of_a_code_alert_and_never_the_value_of_a_secret()
    {
        _answers["/repos/example/shop/code-scanning/alerts?state=open&per_page=100"] = new(HttpStatusCode.OK, """
            [
              { "number": 3, "html_url": "https://github.com/example/shop/security/code-scanning/3",
                "rule": { "id": "js/sql-injection", "security_severity_level": "high", "severity": "error", "description": "Database query built from user-controlled sources" },
                "most_recent_instance": { "location": { "path": "src/db.js", "start_line": 42 } } },
              { "number": 4, "rule": { "id": "js/unused-local", "severity": "note", "description": "Unused variable" } }
            ]
            """);
        _answers["/repos/example/shop/secret-scanning/alerts?state=open&per_page=100&hide_secret=true"] = new(HttpStatusCode.OK, """
            [{ "number": 1, "html_url": "https://github.com/example/shop/security/secret-scanning/1", "secret_type_display_name": "GitHub Personal Access Token", "secret": "ghp_must_never_be_kept" }]
            """);

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;

        shop.CodeScanning.Counts.Should().Be(new AlertCounts(0, 1, 0, 0, 1), "a quality rule is never a vulnerability");
        shop.CodeScanning.Alerts[0].Location.Should().Be("src/db.js:42");
        shop.CodeScanning.Alerts[0].Title.Should().Be("Database query built from user-controlled sources");
        shop.CodeScanning.Alerts[1].Severity.Should().BeNull();
        shop.SecretScanning.Alerts.Should().ContainSingle().Which.Title.Should().Be("GitHub Personal Access Token");
    }

    private const string CiRunsPath = "/repos/example/shop/actions/runs?branch=main&event=push&per_page=20&exclude_pull_requests=true";

    private static string Run(string name, string sha, string? conclusion, int id) =>
        $$"""{ "name": "{{name}}", "head_sha": "{{sha}}", "status": "{{(conclusion is null ? "in_progress" : "completed")}}", "conclusion": {{(conclusion is null ? "null" : $"\"{conclusion}\"")}}, "html_url": "https://github.com/example/shop/actions/runs/{{id}}" }""";

    [Fact]
    public async Task should_report_the_workflow_that_failed_on_the_last_push_even_when_another_one_passed_after_it()
    {
        // CodeQL is listed first (the newest) and passed; the build of the same commit failed: the branch is red. An older commit's failure says nothing
        _answers[CiRunsPath] = new(HttpStatusCode.OK, $$"""{ "workflow_runs": [{{Run("CodeQL", "bbb", "success", 3)}}, {{Run("CI", "bbb", "failure", 2)}}, {{Run("CI", "aaa", "failure", 1)}}] }""");

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;

        shop.Ci!.Workflow.Should().Be("CI");
        shop.Ci.Failed.Should().BeTrue();
    }

    [Fact]
    public async Task should_report_a_workflow_still_running_when_none_of_the_last_push_failed_and_a_past_failure_is_forgotten()
    {
        _answers[CiRunsPath] = new(HttpStatusCode.OK, $$"""{ "workflow_runs": [{{Run("CodeQL", "bbb", "success", 3)}}, {{Run("CI", "bbb", null, 2)}}, {{Run("CI", "aaa", "failure", 1)}}] }""");
        var running = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;
        running.Ci!.Workflow.Should().Be("CI");
        running.Ci.Conclusion.Should().BeNull();
        running.Ci.Failed.Should().BeFalse();
    }

    [Fact]
    public async Task should_report_the_latest_workflow_when_the_last_push_has_no_failure_and_an_older_commit_failed()
    {
        _answers[CiRunsPath] = new(HttpStatusCode.OK, $$"""{ "workflow_runs": [{{Run("CodeQL", "bbb", "success", 3)}}, {{Run("CI", "bbb", "success", 2)}}, {{Run("CI", "aaa", "failure", 1)}}] }""");
        var green = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;
        green.Ci!.Failed.Should().BeFalse();
        green.Ci.Workflow.Should().Be("CodeQL", "the latest, when nothing failed or runs");
    }

    [Fact]
    public async Task should_stay_cautious_and_report_a_failure_when_the_runs_name_no_commit()
    {
        _answers[CiRunsPath] = new(HttpStatusCode.OK, """{ "workflow_runs": [{ "name": "CodeQL", "status": "completed", "conclusion": "success" }, { "name": "CI", "status": "completed", "conclusion": "failure" }] }""");

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;

        shop.Ci!.Failed.Should().BeTrue("runs that name no commit are not told apart, and a failure among them is not hidden");
    }

    [Fact]
    public async Task should_count_every_alert_but_describe_only_the_worst_fifty()
    {
        var alerts = string.Join(',', Enumerable.Range(1, 60).Select(n => $$"""{ "number": {{n}}, "security_advisory": { "severity": "{{(n == 60 ? "critical" : "low")}}", "summary": "Flaw {{n}}" } }"""));
        _answers["/repos/example/shop/dependabot/alerts?state=open&per_page=100"] = new(HttpStatusCode.OK, $"[{alerts}]");

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;

        shop.Dependabot.Counts.Total.Should().Be(60);
        shop.Dependabot.Alerts.Should().HaveCount(AlertScan.MaxAlerts);
        shop.Dependabot.Alerts[0].Id.Should().Be("60", "the critical one is kept first even though it came last");
    }

    [Fact]
    public async Task should_cut_long_text_drop_control_and_direction_characters_and_name_a_bare_alert()
    {
        var summary = new string('x', 300);
        var emoji = new string('y', 199) + "\uD83D\uDE00 and more";
        _answers["/repos/example/shop/dependabot/alerts?state=open&per_page=100"] = new(HttpStatusCode.OK, $$"""
            [
              { "number": 1, "security_advisory": { "severity": "high", "summary": "{{summary}}" } },
              { "number": 2, "security_advisory": { "severity": "low", "summary": "Fix\u202E me\nnow\u001b[0m\uDB40\uDC41" } },
              { "number": 3 },
              { "number": 4, "security_advisory": { "severity": "low", "summary": "{{emoji}}" } }
            ]
            """);

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Should().ContainSingle().Subject;

        shop.Dependabot.Alerts.Single(a => a.Id == "1").Title.Should().HaveLength(201).And.EndWith("…");
        shop.Dependabot.Alerts.Single(a => a.Id == "2").Title.Should().Be("Fix menow[0m");
        shop.Dependabot.Alerts.Single(a => a.Id == "3").Title.Should().Be("Dependency alert");
        shop.Dependabot.Alerts.Single(a => a.Id == "4").Title.Should().Be(new string('y', 199) + "…", "a character outside the basic plane is not cut in two");
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "Dependabot alerts are disabled for this repository.", ScanningState.Off, null)]
    [InlineData(HttpStatusCode.Forbidden, "Code Security must be enabled for this repository to use code scanning.", ScanningState.Off, null)]
    [InlineData(HttpStatusCode.Forbidden, "Resource not accessible by personal access token", ScanningState.Unknown, "http-403")]
    [InlineData(HttpStatusCode.TooManyRequests, "API rate limit exceeded", ScanningState.Unknown, "rate-limited")]
    public void should_tell_a_feature_that_is_off_from_one_the_token_cannot_read(HttpStatusCode status, string message, ScanningState state, string? reason)
    {
        var scan = GitHubRepositorySource.Classify(new GitHubResponse(status, [], null, message));

        scan.State.Should().Be(state);
        scan.Reason.Should().Be(reason);
    }

    [Fact]
    public async Task should_ask_again_with_the_etag_and_reuse_an_unchanged_answer()
    {
        var source = Subject();
        await source.ScanAsync(Source, TestContext.Current.CancellationToken);
        _requests.Clear();

        var repositories = await source.ScanAsync(Source, TestContext.Current.CancellationToken);

        repositories.Should().ContainSingle().Which.Dependabot.Counts.Critical.Should().Be(1);
        _requests.Where(r => r.RequestUri!.AbsolutePath.EndsWith("/dependabot/alerts", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Headers.IfNoneMatch.Should().ContainSingle();
    }

    [Fact]
    public async Task should_follow_next_pages_on_the_api_host_only()
    {
        _answers["/repos/example/shop/dependabot/alerts?state=open&per_page=100"] = new(HttpStatusCode.OK, """[{ "security_advisory": { "severity": "high" } }]""", $"<{Api}/repositories/1/dependabot/alerts?after=x>; rel=\"next\"");
        _answers["/repositories/1/dependabot/alerts?after=x"] = new(HttpStatusCode.OK, """[{ "security_advisory": { "severity": "low" } }]""", "<https://elsewhere.example/steal>; rel=\"next\"");

        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Single();

        shop.Dependabot.Counts.Should().Be(new AlertCounts(0, 1, 0, 1, 0));
        _requests.Should().OnlyContain(r => r.RequestUri!.Host == "api.github.com");
    }

    [Fact]
    public async Task should_never_ask_for_the_secrets_themselves()
    {
        await Subject().ScanAsync(Source, TestContext.Current.CancellationToken);

        _requests.Where(r => r.RequestUri!.AbsolutePath.EndsWith("/secret-scanning/alerts", StringComparison.Ordinal))
            .Should().ContainSingle().Which.RequestUri!.Query.Should().Contain("hide_secret=true", "a leaked secret in clear text would sit in the ETag cache");
    }

    [Fact]
    public async Task should_replace_a_cached_answer_that_changed_even_when_it_has_the_same_length()
    {
        var source = Subject();
        await source.ScanAsync(Source, TestContext.Current.CancellationToken);

        _answers["/repos/example/shop/dependabot/alerts?state=open&per_page=100"] = new(HttpStatusCode.OK, """[{ "security_advisory": { "severity": "high" } }, { "security_advisory": { "severity": "low" } }]""");
        var shop = (await source.ScanAsync(Source, TestContext.Current.CancellationToken)).Single();

        shop.Dependabot.Counts.Should().Be(new AlertCounts(0, 1, 0, 1, 0), "the new answer, not the cached one");
    }

    [Fact]
    public async Task should_stop_when_the_token_is_rejected()
    {
        _answers["/user"] = new(HttpStatusCode.Unauthorized, """{ "message": "Bad credentials" }""");
        _answers["/users/example"] = new(HttpStatusCode.Unauthorized, """{ "message": "Bad credentials" }""");

        var scan = () => Subject().ScanAsync(Source, TestContext.Current.CancellationToken);

        (await scan.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task should_list_the_private_repositories_of_the_token_owner_and_leave_other_owners_alone()
    {
        Ok("/users/someone", """{ "login": "someone", "type": "User" }""");
        Ok("/user/repos?affiliation=owner&visibility=all&sort=pushed&per_page=100", """[{ "name": "notes", "full_name": "someone/notes", "owner": { "login": "someone" }, "html_url": "https://github.com/someone/notes", "private": true, "pushed_at": "2026-01-20T00:00:00Z", "default_branch": "main", "archived": false, "fork": false }]""");
        var mine = Source with { Owners = ["someone"] };

        var repositories = await Subject().ScanAsync(mine, TestContext.Current.CancellationToken);

        repositories.Should().ContainSingle().Which.Should().Match<CodeRepository>(r => r.FullName == "someone/notes" && r.Visibility == "private");
    }

    [Fact]
    public async Task should_scan_an_included_repository_that_no_owner_covers_unless_it_is_excluded()
    {
        Ok("/repos/other/lib", """{ "name": "lib", "full_name": "other/lib", "owner": { "login": "other" }, "html_url": "https://github.com/other/lib", "private": false, "pushed_at": "2020-01-01T00:00:00Z", "default_branch": "main", "archived": false, "fork": false }""");
        var source = Source with { Include = ["other/lib", "example/test-y"] };

        var repositories = await Subject().ScanAsync(source, TestContext.Current.CancellationToken);

        repositories.Select(r => r.FullName).Should().BeEquivalentTo("example/shop", "other/lib");
        _requests.Should().NotContain(r => r.RequestUri!.AbsolutePath == "/repos/example/test-y", "an excluded repository is not even read");
    }

    [Fact]
    public async Task should_scan_forks_and_archived_repositories_when_asked_to()
    {
        var everything = Source with { Forks = true, Archived = true };

        var repositories = await Subject().ScanAsync(everything, TestContext.Current.CancellationToken);

        repositories.Select(r => r.FullName).Should().BeEquivalentTo("example/shop", "example/archived", "example/fork");
    }

    [Fact]
    public async Task should_list_a_repository_whose_answers_cannot_be_read_with_its_scans_unknown_and_scan_the_others()
    {
        Ok("/orgs/example/repos?type=all&sort=pushed&per_page=100", $"[{Repo("shop", "2026-01-20T00:00:00Z")}, {Repo("broken", "2026-01-19T00:00:00Z")}]");
        Ok("/repos/example/broken/dependabot/alerts?state=open&per_page=100", "this is not json");

        var repositories = await Subject().ScanAsync(Source, TestContext.Current.CancellationToken);

        repositories.Select(r => r.FullName).Should().BeEquivalentTo("example/shop", "example/broken");
        repositories.Single(r => r.Name == "shop").Dependabot.State.Should().Be(ScanningState.On);
        repositories.Single(r => r.Name == "broken").Should().Match<CodeRepository>(r => r.Dependabot.State == ScanningState.Unknown && r.CodeScanning.State == ScanningState.Unknown);
    }

    [Theory]
    [InlineData("https://github.com/example/desktop-app", "example/desktop-app")]
    [InlineData("https://github.com/example/desktop-app/", "example/desktop-app")]
    [InlineData("https://github.com/example/desktop-app.git", "example/desktop-app")]
    [InlineData("HTTP://GITHUB.COM/example/desktop-app", "example/desktop-app")]
    [InlineData("https://gitlab.com/example/desktop-app", null)]
    [InlineData("https://github.com/example/desktop-app/tree/main", null)]
    [InlineData("not a url", null)]
    public void should_read_a_repository_from_the_oci_source_label_of_an_image_only_when_it_is_github(string label, string? expected)
    {
        Subject().RepositoryOfSourceLabel(label).Should().Be(expected);
    }

    [Theory]
    [InlineData("ghcr.io/example/api:2", "example/api")]
    [InlineData("example/api:2", "example/api")]
    [InlineData("quay.io/example/api:2", null)]
    public void should_read_a_repository_from_the_name_of_an_image_published_where_github_publishes(string image, string? expected)
    {
        Subject().RepositoryOfImage(ImageReference.Parse(image)!).Should().Be(expected);
    }

    [Fact]
    public async Task should_build_the_address_of_the_dependabot_pull_requests_from_the_repositorys_page()
    {
        var shop = (await Subject().ScanAsync(Source, TestContext.Current.CancellationToken)).Single();

        shop.DependabotPullsUrl.Should().Be(new Uri("https://github.com/example/shop/pulls/app%2Fdependabot"));
    }

    [Fact]
    public async Task should_read_a_github_enterprise_server_at_its_own_api_address_with_its_own_token()
    {
        _configuration["GHES_TOKEN"] = "server-token";
        var server = Source with { TokenVariable = "GHES_TOKEN", ApiUrl = new Uri("https://github.example/api/v3/") };
        Ok("/api/v3/user", """{ "login": "someone" }""");
        Ok("/api/v3/users/example", """{ "login": "example", "type": "Organization" }""");
        Ok("/api/v3/orgs/example/repos?type=all&sort=pushed&per_page=100", "[]");

        await Subject().ScanAsync(server, TestContext.Current.CancellationToken);

        _requests.Should().NotBeEmpty().And.OnlyContain(r => r.RequestUri!.Host == "github.example" && r.Headers.Authorization!.ToString() == "Bearer server-token");
    }

    [Fact]
    public void should_read_only_github_sources()
    {
        Subject().Supports(Source).Should().BeTrue();
    }

    [Fact]
    public void should_report_a_missing_token()
    {
        _configuration.Clear();

        Subject().GetConfigurationError(Source).Should().Be(GitHubRepositorySource.TokenMissing);
    }

    private void Ok(string path, string body) => _answers[path] = new Answer(HttpStatusCode.OK, body);

    private static string Repo(string name, string pushedAt, bool archived = false, bool fork = false) => $$"""
        { "name": "{{name}}", "full_name": "example/{{name}}", "owner": { "login": "example" }, "html_url": "https://github.com/example/{{name}}",
          "private": false, "visibility": "public", "language": "C#", "pushed_at": "{{pushedAt}}", "default_branch": "main",
          "archived": {{(archived ? "true" : "false")}}, "fork": {{(fork ? "true" : "false")}} }
        """;

    private GitHubRepositorySource Subject()
    {
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(GitHubRepositorySource.HttpClientName)
            .Returns(_ => new HttpClient(new Handler(this)) { BaseAddress = GitHubRepositorySource.ApiBaseAddress });

        return new GitHubRepositorySource(factory, new ConfigurationBuilder().AddInMemoryCollection(_configuration).Build(), _clock);
    }

    private sealed record Answer(HttpStatusCode Status, string Body, string? Link = null);

    private sealed class Handler(GitHubRepositorySourceFixture fixture) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (fixture._requests)
            {
                fixture._requests.Add(request);
            }

            var path = request.RequestUri!.PathAndQuery;
            if (!fixture._answers.TryGetValue(path, out var answer))
            {
                answer = new Answer(HttpStatusCode.NotFound, """{ "message": "Not Found" }""");
            }

            var etag = $"\"{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(answer.Body)))[..16]}\"";
            if (request.Headers.IfNoneMatch.Any(tag => tag.Tag == etag))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotModified));
            }

            var response = new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") };
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
            if (answer.Link is not null)
            {
                response.Headers.Add("Link", answer.Link);
            }

            return Task.FromResult(response);
        }
    }
}
