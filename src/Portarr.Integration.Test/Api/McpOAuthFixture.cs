using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Portarr.Core.Accounts;
using Portarr.Core.Workloads;
using Portarr.Mcp.OAuth;

namespace Portarr.Integration.Test.Api;

/// <summary>A host with the MCP server on and OAuth configured, trusting tokens signed by a key the tests hold.</summary>
public sealed class McpOAuthHost : IAsyncLifetime
{
    public const string Issuer = "https://idp.homelab.example/realms/home";
    public const string Resource = "https://portarr-mcp.homelab.example/mcp";

    private const string Catalog = """
        environments:
          - { id: server-1, name: Server 1, docker: { url: "http://socket-proxy:2375" } }
        apps:
          - id: jellyfin
            name: Jellyfin
            workloads: [{ runtime: docker@server-1, match: { name: jellyfin } }]
        """;

    private readonly TestDatabase _database;

    public McpOAuthHost(TestDatabase database)
    {
        _database = database;
    }

    /// <summary>The identity provider's signing key.</summary>
    public RsaSecurityKey SigningKey { get; } = new(RSA.Create(2048)) { KeyId = "idp-key" };

    public PortarrFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var options = await _database.CreateOptionsAsync();
        await File.WriteAllTextAsync(Path.Combine(options.DataFolder, "catalog.yaml"), Catalog);
        var settings = new Dictionary<string, string?>
        {
            ["Mcp:Enabled"] = "true",
            ["Mcp:OAuth:Authority"] = Issuer,
            ["Mcp:OAuth:Resource"] = Resource,
        };

        // The tests are the identity provider: its configuration (issuer, keys) is given, never fetched.
        Factory = new PortarrFactory(options, settings, services => services.PostConfigure<JwtBearerOptions>(McpOAuth.TokenScheme, jwt =>
        {
            var configuration = new OpenIdConnectConfiguration { Issuer = Issuer };
            configuration.SigningKeys.Add(SigningKey);
            jwt.Configuration = configuration;
            jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
        }));
        Factory.Workloads.Workloads["server-1"] = [FakeWorkloadSource.Container("server-1", "jellyfin")];
        await Factory.Services.GetRequiredService<IWorkloadInventory>().RefreshAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
}

/// <summary>
/// OAuth on the MCP endpoint (D-136): the 401 points to the protected resource metadata, a token from the configured
/// identity provider for this resource opens <c>/mcp</c> as the account linked to its subject, and nothing else does.
/// </summary>
[Trait("Category", "Integration")]
public sealed class McpOAuthFixture : IClassFixture<McpOAuthHost>
{
    private readonly McpOAuthHost _host;

    public McpOAuthFixture(McpOAuthHost host)
    {
        _host = host;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task should_point_an_unauthenticated_client_to_the_metadata()
    {
        using var client = _host.Factory.CreateClient();

        using var response = await client.SendAsync(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var challenge = response.Headers.WwwAuthenticate.Should().ContainSingle().Subject;
        challenge.Scheme.Should().Be("Bearer");

        // On the resource's own address, never the Host a reverse proxy rewrote.
        challenge.Parameter.Should().Contain("resource_metadata=\"https://portarr-mcp.homelab.example/.well-known/oauth-protected-resource/mcp\"")
            .And.Contain("scope=\"portarr-mcp\"");
    }

    [Theory]
    [InlineData("/.well-known/oauth-protected-resource/mcp")]
    [InlineData("/.well-known/oauth-protected-resource")]
    public async Task should_serve_the_metadata_without_signing_in(string path)
    {
        using var client = _host.Factory.CreateClient();

        var metadata = await client.GetFromJsonAsync<JsonElement>(path, Token);

        metadata.GetProperty("resource").GetString().Should().Be(McpOAuthHost.Resource);
        metadata.GetProperty("authorization_servers").EnumerateArray().Select(s => s.GetString()).Should().Equal(McpOAuthHost.Issuer);
        metadata.GetProperty("scopes_supported").EnumerateArray().Select(s => s.GetString()).Should().Equal("portarr-mcp");
    }

    [Fact]
    public async Task should_answer_as_the_account_linked_to_the_token_subject()
    {
        await LinkAsync("Admin", "subject-admin");
        using var client = _host.Factory.CreateClient();

        using var initialize = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-admin")), Token);
        using var call = await client.SendAsync(WithToken(McpTestClient.Request("tools/call", """{"name":"get_app","arguments":{"app":"jellyfin"}}""", null), Jwt("subject-admin")), Token);

        initialize.StatusCode.Should().Be(HttpStatusCode.OK);
        call.StatusCode.Should().Be(HttpStatusCode.OK);
        (await call.Content.ReadAsStringAsync(Token)).Should().Contain("Jellyfin");
    }

    [Fact]
    public async Task should_keep_the_role_of_the_linked_account()
    {
        await LinkAsync("Guest", "subject-guest");
        using var client = _host.Factory.CreateClient();

        using var call = await client.SendAsync(WithToken(McpTestClient.Request("tools/call", """{"name":"get_infrastructure","arguments":{}}""", null), Jwt("subject-guest")), Token);

        // A Guest's token reaches the endpoint, and the tool refuses what a Guest may not read, like the Guest's key would.
        call.StatusCode.Should().Be(HttpStatusCode.OK);
        (await call.Content.ReadAsStringAsync(Token)).Should().Contain("Not allowed");
    }

    [Fact]
    public async Task should_refuse_a_token_no_account_is_linked_to_and_say_so_in_the_activity()
    {
        using var client = _host.Factory.CreateClient();

        using var response = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-nobody", name: "someone@homelab.example")), Token);

        // 403, not 401: the token is good, a new sign-in would not help.
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        using var admin = await _host.Factory.CreateSignedInClientAsync();
        var activity = await admin.GetFromJsonAsync<JsonElement>("/api/v1/users/activity", Token);
        activity.EnumerateArray().Should().Contain(e => e.GetProperty("event").GetString() == "mcp.oauth-unlinked" && e.GetProperty("subject").GetString() == "subject-nobody");
    }

    public static TheoryData<string> Forged => ["audience", "issuer", "expired", "key"];

    [Theory]
    [MemberData(nameof(Forged))]
    public async Task should_refuse_a_token_issued_for_another_resource_by_another_issuer_expired_or_forged(string flaw)
    {
        await LinkAsync("Admin", "subject-admin");
        var token = flaw switch
        {
            "audience" => Jwt("subject-admin", audience: "https://mnemarr.homelab.example/mcp"),
            "issuer" => Jwt("subject-admin", issuer: "https://idp.homelab.example/realms/other"),
            "expired" => Jwt("subject-admin", expired: true),
            _ => Jwt("subject-admin", key: new RsaSecurityKey(RSA.Create(2048)) { KeyId = "idp-key" }),
        };
        using var client = _host.Factory.CreateClient();

        using var response = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), token), Token);

        // Refused by the token check itself: the client is told again where to sign in.
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().Contain("resource_metadata=");
    }

    [Fact]
    public async Task should_close_the_door_to_a_linked_account_once_it_is_disabled()
    {
        var operatorId = await LinkAsync("Operator", "subject-operator");
        using var client = _host.Factory.CreateClient();
        using var before = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-operator")), Token);
        using var manager = await _host.Factory.CreateSignedInClientAsync();

        using var disabled = await manager.PutAsJsonAsync($"/api/v1/users/{operatorId}", new { disabled = true }, Token);
        using var after = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-operator")), Token);

        before.StatusCode.Should().Be(HttpStatusCode.OK);
        disabled.StatusCode.Should().Be(HttpStatusCode.OK);
        after.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task should_still_accept_api_keys_on_the_endpoint()
    {
        using var admin = await _host.Factory.CreateSignedInClientAsync();
        using var created = await admin.PostAsJsonAsync("/api/v1/auth/keys", new { name = "mcp", scope = "full" }, Token);
        var key = (await created.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("value").GetString()!;
        using var client = _host.Factory.CreateClient();

        using var header = await client.SendAsync(McpTestClient.Request("initialize", McpTestClient.Initialize, key), Token);
        using var bearer = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), key), Token);
        using var wrong = await client.SendAsync(McpTestClient.Request("initialize", McpTestClient.Initialize, "ptr_not-a-key"), Token);

        header.StatusCode.Should().Be(HttpStatusCode.OK);
        bearer.StatusCode.Should().Be(HttpStatusCode.OK);
        wrong.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task should_show_a_link_made_with_another_identity_provider_as_no_link()
    {
        using var manager = await _host.Factory.CreateSignedInClientAsync();
        (await _host.Factory.CreateSignedInClientAsync("Observer")).Dispose();
        var observer = await UserIdAsync(manager, "Observer");
        var accounts = _host.Factory.Services.GetRequiredService<IAccountService>();
        (await accounts.SetExternalIdentityAsync(new AccountActor("system", null, null), observer, "https://idp.homelab.example/realms/before", "subject-moved", Token)).Succeeded.Should().BeTrue();
        using var client = _host.Factory.CreateClient();

        var users = await manager.GetFromJsonAsync<JsonElement>("/api/v1/users", Token);
        using var call = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-moved")), Token);
        using var relinked = await manager.PutAsJsonAsync($"/api/v1/users/{observer}", new { externalSubject = "subject-moved" }, Token);
        using var again = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-moved")), Token);

        // The authority changed since the link was made: the link opens nothing, and the UI says so rather than show it.
        users.EnumerateArray().Single(u => u.GetProperty("id").GetInt32() == observer).GetProperty("externalSubject").ValueKind.Should().Be(JsonValueKind.Null);
        call.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        relinked.StatusCode.Should().Be(HttpStatusCode.OK);
        again.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task should_not_open_the_rest_of_the_api_with_a_token()
    {
        await LinkAsync("Admin", "subject-admin");
        using var client = _host.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/apps");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Jwt("subject-admin"));

        using var response = await client.SendAsync(request, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task should_link_an_identity_to_one_account_only_and_unlink_it()
    {
        var admin = await LinkAsync("Admin", "subject-shared");
        using var manager = await _host.Factory.CreateSignedInClientAsync();
        (await _host.Factory.CreateSignedInClientAsync("Observer")).Dispose();
        var observer = await UserIdAsync(manager, "Observer");

        using var taken = await manager.PutAsJsonAsync($"/api/v1/users/{observer}", new { displayName = "Renamed", externalSubject = "subject-shared" }, Token);
        using var invalid = await manager.PutAsJsonAsync($"/api/v1/users/{observer}", new { externalSubject = "not a subject" }, Token);
        using var unlinked = await manager.PutAsJsonAsync($"/api/v1/users/{admin}", new { externalSubject = "" }, Token);
        using var client = _host.Factory.CreateClient();
        using var call = await client.SendAsync(WithToken(McpTestClient.Request("initialize", McpTestClient.Initialize, null), Jwt("subject-shared")), Token);

        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var users = await manager.GetFromJsonAsync<JsonElement>("/api/v1/users", Token);
        users.EnumerateArray().Single(u => u.GetProperty("id").GetInt32() == observer).GetProperty("displayName").GetString().Should().NotBe("Renamed", "a refused link changes nothing else");
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        unlinked.StatusCode.Should().Be(HttpStatusCode.OK);
        (await unlinked.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("externalSubject").ValueKind.Should().Be(JsonValueKind.Null);
        call.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<int> LinkAsync(string role, string subject)
    {
        using var manager = await _host.Factory.CreateSignedInClientAsync();
        if (role != "Admin")
        {
            (await _host.Factory.CreateSignedInClientAsync(role)).Dispose();
        }

        var id = await UserIdAsync(manager, role);
        using var response = await manager.PutAsJsonAsync($"/api/v1/users/{id}", new { externalSubject = subject }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("externalSubject").GetString().Should().Be(subject);
        return id;
    }

    private static async Task<int> UserIdAsync(HttpClient manager, string role)
    {
        var users = await manager.GetFromJsonAsync<JsonElement>("/api/v1/users", Token);
        var username = role == "Admin" ? PortarrFactory.AdminUser : $"{role.ToLowerInvariant()}-user";
        return users.EnumerateArray().Single(u => u.GetProperty("username").GetString() == username).GetProperty("id").GetInt32();
    }

    private static HttpRequestMessage WithToken(HttpRequestMessage request, string token)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    /// <summary>
    /// An access token as the identity provider would issue it. Valid both by the wall clock and by the test clock, which the
    /// validation may read: from an hour before the earlier of the two to an hour after the later; expired before both.
    /// </summary>
    private string Jwt(string subject, string? audience = null, string? issuer = null, bool expired = false, SecurityKey? key = null, string? name = null)
    {
        var now = DateTime.UtcNow;
        var test = _host.Factory.Clock.GetUtcNow().UtcDateTime;
        var earliest = now < test ? now : test;
        var latest = now > test ? now : test;
        var claims = new Dictionary<string, object> { ["sub"] = subject, ["scope"] = "portarr-mcp" };
        if (name is not null)
        {
            claims["preferred_username"] = name;
        }

        return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer ?? McpOAuthHost.Issuer,
            Audience = audience ?? McpOAuthHost.Resource,
            Claims = claims,
            IssuedAt = earliest.AddHours(-2),
            NotBefore = earliest.AddHours(-2),
            Expires = expired ? earliest.AddHours(-1) : latest.AddHours(1),
            SigningCredentials = new SigningCredentials(key ?? _host.SigningKey, SecurityAlgorithms.RsaSha256),
        });
    }
}
