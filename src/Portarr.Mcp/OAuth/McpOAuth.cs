using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Portarr.Core.Accounts;
using Portarr.Core.Configuration;
using Portarr.Http.Authentication;

namespace Portarr.Mcp.OAuth;

/// <summary>
/// OAuth on the MCP endpoint (D-136, ADR 0028). Portarr is an OAuth protected resource (RFC 9728): it publishes which
/// authorization server issues its tokens, announces that document in the 401 of <c>/mcp</c>, and accepts there an access
/// token from that server whose audience is this resource. The token's subject must be linked to a Portarr account; the
/// call then runs as that account, exactly like its API key. The API keys keep working: on <c>/mcp</c> a bearer that looks
/// like a JWT goes to the token handler, anything else to the key handler. Off until <see cref="McpOAuthOptions"/> is set.
/// </summary>
public static class McpOAuth
{
    /// <summary>Validates the identity provider's access tokens (JWT bearer).</summary>
    public const string TokenScheme = "McpOAuth";

    /// <summary>The scheme of <c>/mcp</c>: picks the token or the key handler per request.</summary>
    public const string Scheme = "Mcp";

    /// <summary>Answers the 401 of <c>/mcp</c>, with the metadata address when OAuth is on.</summary>
    public const string ChallengeScheme = "McpChallenge";

    /// <summary>Where the protected resource metadata is served (RFC 9728 §3), followed by the resource's path.</summary>
    public const string MetadataPath = "/.well-known/oauth-protected-resource";

    /// <summary>The claim of the token's subject (OpenID Connect).</summary>
    public const string SubjectClaim = "sub";

    public static IServiceCollection AddPortarrMcpOAuth(this IServiceCollection services)
    {
        services.AddSingleton<UnlinkedIdentityLog>();
        services.AddAuthentication()
            .AddJwtBearer(TokenScheme)
            .AddScheme<AuthenticationSchemeOptions, McpChallengeHandler>(ChallengeScheme, null)
            .AddPolicyScheme(Scheme, Scheme, options =>
            {
                options.ForwardChallenge = ChallengeScheme;
                options.ForwardForbid = ChallengeScheme;
            });

        // Read when a request comes, so every configuration source counts (the tests set it after registration).
        services.AddOptions<PolicySchemeOptions>(Scheme).Configure<IOptionsMonitor<McpOAuthOptions>>((options, oauth) =>
            options.ForwardDefaultSelector = context => oauth.CurrentValue.IsEnabled && HasJwt(context.Request) ? TokenScheme : ApiKeyAuthenticationHandler.SchemeName);

        // The default scheme sends a key on /mcp to the scheme of /mcp too, so a token is validated once, by the right handler.
        services.PostConfigure<PolicySchemeOptions>(Portarr.Http.Authentication.AuthenticationServiceCollectionExtensions.DefaultScheme, options =>
        {
            var inner = options.ForwardDefaultSelector;
            options.ForwardDefaultSelector = context =>
                McpServiceCollectionExtensions.IsMcpRequest(context) && ApiKeyAuthenticationHandler.HasKey(context.Request) ? Scheme : inner?.Invoke(context);
        });

        services.AddOptions<JwtBearerOptions>(TokenScheme).Configure<IOptions<McpOAuthOptions>>((options, oauth) =>
        {
            var value = oauth.Value;
            if (!value.IsEnabled)
            {
                return;
            }

            options.Authority = value.Issuer;
            options.RequireHttpsMetadata = value.Issuer!.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            options.MapInboundClaims = false;
            options.TokenValidationParameters.ValidIssuer = value.Issuer;
            options.TokenValidationParameters.ValidAudience = value.Resource!.Trim();
            options.TokenValidationParameters.NameClaimType = SubjectClaim;
            options.Events = new JwtBearerEvents { OnTokenValidated = OnTokenValidatedAsync };
        });

        return services;
    }

    /// <summary>Serves the protected resource metadata (RFC 9728) at the well-known address, bare and followed by the resource's path.</summary>
    public static void MapPortarrMcpOAuthMetadata(this WebApplication app, string rateLimitPolicy)
    {
        var oauth = app.Services.GetRequiredService<IOptions<McpOAuthOptions>>().Value;
        if (!oauth.IsEnabled)
        {
            return;
        }

        var metadata = Metadata(oauth);
        var paths = new[] { MetadataPath, MetadataPath + new Uri(oauth.Resource!.Trim()).AbsolutePath.TrimEnd('/') }.Distinct(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            app.MapGet(path, () => Results.Json(metadata)).AllowAnonymous().RequireRateLimiting(rateLimitPolicy);
        }
    }

    /// <summary>The metadata document: this resource, its authorization server, the scope to ask for.</summary>
    public static ProtectedResourceMetadata Metadata(McpOAuthOptions oauth) =>
        new(oauth.Resource!.Trim(), [oauth.Issuer!], [oauth.Scope], ["header"], BuildInfoName);

    /// <summary>The absolute address of the metadata, on the resource's own origin (never the Host a proxy rewrote).</summary>
    public static string MetadataUri(McpOAuthOptions oauth)
    {
        var resource = new Uri(oauth.Resource!.Trim());
        return resource.GetLeftPart(UriPartial.Authority) + MetadataPath + resource.AbsolutePath.TrimEnd('/');
    }

    /// <summary>A bearer in the Authorization header that has the three parts of a JWT (an API key never does).</summary>
    public static bool HasJwt(HttpRequest request)
    {
        if (!string.IsNullOrEmpty(request.Headers[ApiKeys.HeaderName].ToString()))
        {
            return false;
        }

        var authorization = request.Headers.Authorization.ToString();
        const string bearer = "Bearer ";
        if (!authorization.StartsWith(bearer, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var token = authorization[bearer.Length..].Trim();
        return token.StartsWith("eyJ", StringComparison.Ordinal) && token.Count(c => c == '.') == 2;
    }

    private const string BuildInfoName = "Portarr";

    /// <summary>Replaces the token's claims with the linked account's principal, or marks it unlinked (refused with a 403).</summary>
    private static async Task OnTokenValidatedAsync(TokenValidatedContext context)
    {
        var services = context.HttpContext.RequestServices;
        var oauth = services.GetRequiredService<IOptions<McpOAuthOptions>>().Value;
        var subject = context.Principal?.FindFirstValue(SubjectClaim);
        if (string.IsNullOrEmpty(subject))
        {
            context.Fail("The token has no subject.");
            return;
        }

        var identity = await services.GetRequiredService<IAccountService>().ResolveExternalAsync(oauth.Issuer!, subject, context.HttpContext.RequestAborted);
        if (identity is not null)
        {
            context.Principal = PortarrClaims.CreatePrincipal(identity, AuthMethods.OAuth, TokenScheme);
            return;
        }

        var name = context.Principal?.FindFirstValue("preferred_username") ?? context.Principal?.FindFirstValue("email");
        if (name is { Length: > AccountService.MaximumExternalLength })
        {
            name = name[..AccountService.MaximumExternalLength];
        }

        await services.GetRequiredService<UnlinkedIdentityLog>().RecordAsync(subject, name, Portarr.Http.HttpServiceCollectionExtensions.ClientKey(context.HttpContext), context.HttpContext.RequestAborted);
        context.Principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(PortarrClaims.Method, AuthMethods.OAuthUnlinked), new Claim(SubjectClaim, subject)],
            TokenScheme));
    }
}

/// <summary>The protected resource metadata (RFC 9728 §2), with the fields a client needs.</summary>
public sealed record ProtectedResourceMetadata(
    [property: JsonPropertyName("resource")] string Resource,
    [property: JsonPropertyName("authorization_servers")] IReadOnlyList<string> AuthorizationServers,
    [property: JsonPropertyName("scopes_supported")] IReadOnlyList<string> ScopesSupported,
    [property: JsonPropertyName("bearer_methods_supported")] IReadOnlyList<string> BearerMethodsSupported,
    [property: JsonPropertyName("resource_name")] string ResourceName);

/// <summary>
/// The 401 and 403 of <c>/mcp</c>. With OAuth on, the 401 says where the metadata is and which scope to ask for (RFC 9728
/// §5.1), which is how a client such as claude.ai learns how to sign in; otherwise it asks for a key as before.
/// </summary>
public sealed class McpChallengeHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private readonly IOptionsMonitor<McpOAuthOptions> _oauth;

    public McpChallengeHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder, IOptionsMonitor<McpOAuthOptions> oauth)
        : base(options, logger, encoder)
    {
        _oauth = oauth;
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        var oauth = _oauth.CurrentValue;
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = oauth.IsEnabled
            ? $"Bearer realm=\"portarr\", resource_metadata=\"{McpOAuth.MetadataUri(oauth)}\", scope=\"{oauth.Scope}\""
            : "Bearer realm=\"portarr\"";
        return Task.CompletedTask;
    }

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}

/// <summary>
/// Writes a valid token whose subject no account is linked to into the activity log, once per subject and per ten
/// minutes (a client retries): the line gives the administrator the subject to link (Settings, Users).
/// </summary>
public sealed class UnlinkedIdentityLog
{
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10);

    private readonly IAuthAuditLog _audit;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UnlinkedIdentityLog> _logger;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTimeOffset> _seen = new(StringComparer.Ordinal);

    public UnlinkedIdentityLog(IAuthAuditLog audit, TimeProvider timeProvider, ILogger<UnlinkedIdentityLog> logger)
    {
        _audit = audit;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task RecordAsync(string subject, string? name, string? client, CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        if (_seen.TryGetValue(subject, out var last) && now - last < Quiet)
        {
            return;
        }

        _seen[subject] = now;
        _logger.LogWarning("An OAuth token for {Subject} reached /mcp, but no enabled account is linked to it: link it in Settings, Users", subject);
        await _audit.AppendAsync("mcp.oauth-unlinked", name ?? "-", subject, "no enabled account is linked to this identity", client, cancellationToken);
    }
}
