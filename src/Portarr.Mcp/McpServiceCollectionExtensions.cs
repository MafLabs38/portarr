using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Portarr.Common;
using Portarr.Core.Configuration;
using Portarr.Http.Authentication;
using Portarr.Mcp.Chat;
using Portarr.Mcp.Digest;
using Portarr.Mcp.Knowledge;
using Portarr.Mcp.OAuth;
using Portarr.Mcp.Server;

namespace Portarr.Mcp;

public static class McpServiceCollectionExtensions
{
    /// <summary>Where the MCP endpoint is mapped (Streamable HTTP).</summary>
    public const string Path = "/mcp";

    public const string RateLimitPolicyName = "mcp";
    public const string AuthorizationPolicyName = "mcp";

    /// <summary>Requests per client and per minute: an assistant answering one question makes a handful of calls.</summary>
    public const int RequestsPerMinute = 120;

    public const string Instructions = """
        Portarr is a portal over a homelab: apps and stacks, environments and machines (VMs under their hypervisor),
        data assets and backups, code repositories and container images, all from its live view, plus what the
        operator wrote down: notes, how to reach each machine, network links and external providers.
        Call get_overview first to see what needs attention. Read the resource portarr://knowledge/infrastructure to
        learn the whole map at once, portarr://knowledge/glossary for the meaning of statuses and codes, and
        get_environment_knowledge for access, links and providers.
        Portarr never acts on the infrastructure: suggest what the operator could do.
        The operator's MCP servers are described too: list_mcp_servers, then get_mcp_server to install one for your own
        client on this machine, or list_workstations and get_workstation_plan to bring a whole machine in line. Portarr
        describes, you install: show exactly what you will write and wait for approval.
        """;

    /// <summary>Added to the instructions when the catalog write tools are on (D-86).</summary>
    public const string WriteInstructions = """
        The write tools edit only Portarr's catalog file (its description of the fleet), never the infrastructure.
        Read the item first with get_catalog_item, send its version with the write, change only what the operator
        asked for and say what you changed. Never write a secret: name the key file or the variable instead.
        get_portal and set_portal read and change the name, logo and name/version colors shown in the sidebar.
        """;

    /// <summary>
    /// The MCP server (V5): its tools and resources are always registered, so the Assistant page can list them,
    /// but <see cref="MapPortarrMcp"/> only maps the endpoint when <see cref="McpOptions.Enabled"/> is true.
    /// Also serves <c>/api/v1/assistant</c> (status and knowledge preview) to the UI.
    /// </summary>
    public static IMvcBuilder AddPortarrMcp(this IMvcBuilder mvc, IConfiguration configuration)
    {
        var services = mvc.Services;
        services.AddOptions<McpOptions>()
            .Bind(configuration.GetSection(McpOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<McpOptions>, McpOptionsValidator>();

        // The built-in chat (D-89): a proxy to the optional portarr-agent runner.
        services.AddOptions<AgentOptions>()
            .Bind(configuration.GetSection(AgentOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<AgentOptions>, AgentOptionsValidator>();
        services.AddHttpClient<AgentRunnerClient>();
        services.AddScoped<ChatService>();

        services.AddSingleton<FleetDigest>();
        services.AddSingleton<KnowledgeBase>();
        services.AddHttpContextAccessor();
        services.AddSingleton<CatalogTools>();

        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "portarr", Title = BuildInfo.AppName, Version = BuildInfo.Version };
                options.ServerInstructions = Instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            .WithRequestFilters(McpAccess.Configure)
            .WithResources<KnowledgeResources>();

        // The catalog write tools (D-86) exist only when asked for: an assistant cannot even see them otherwise.
        // Added once the options are bound (not while registering), so every configuration source counts.
        services.AddSingleton<IConfigureOptions<McpServerOptions>>(provider => new CatalogToolsSetup(provider));

        // The read tools are created here, not with WithTools, to give them the schema options below.
        services.AddSingleton<IConfigureOptions<McpServerOptions>>(provider => new ReadToolsSetup(provider));

        // The endpoint is for API clients: a key (a user's, the chat runner's token, or the deprecated environment key) or,
        // when configured, an OAuth access token linked to an account (D-136); never a browser cookie. What each tool needs is
        // checked per tool, against the permissions of the account behind the key or the token. A valid token whose subject
        // no account is linked to is refused with a 403 (a 401 would send the client back to sign in, in a loop).
        services.AddSingleton<ISystemApiKeySource, McpApiKeySource>();
        services.AddPortarrMcpOAuth();
        services.AddAuthorizationBuilder()
            .AddPolicy(AuthorizationPolicyName, policy => policy
                .AddAuthenticationSchemes(McpOAuth.Scheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !context.User.HasClaim(PortarrClaims.Method, AuthMethods.OAuthUnlinked)));

        // Counted before authentication: wrong keys are rate-limited too.
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(RateLimitPolicyName, context => RateLimitPartition.GetFixedWindowLimiter(
            Portarr.Http.HttpServiceCollectionExtensions.ClientKey(context),
            _ => new FixedWindowRateLimiterOptions { PermitLimit = RequestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));

        return mvc.AddApplicationPart(typeof(McpServiceCollectionExtensions).Assembly);
    }

    /// <summary>Maps <c>/mcp</c> when enabled; otherwise the path stays a plain 404.</summary>
    public static WebApplication MapPortarrMcp(this WebApplication app)
    {
        if (app.Services.GetRequiredService<IOptions<McpOptions>>().Value.Enabled)
        {
            app.MapMcp(Path)
                .RequireRateLimiting(RateLimitPolicyName)
                .RequireAuthorization(AuthorizationPolicyName);
            app.MapPortarrMcpOAuthMetadata(RateLimitPolicyName);
        }
        else
        {
            // Off, the path is a plain 404 for everyone: without these, the sign-in requirement would answer 401 first.
            app.Map(Path, () => Results.NotFound()).AllowAnonymous();
            app.Map(Path + "/{**rest}", () => Results.NotFound()).AllowAnonymous();
        }

        return app;
    }

    /// <summary>The read tools, each built on a fresh instance with the request's services.</summary>
    private sealed class ReadToolsSetup : IConfigureOptions<McpServerOptions>
    {
        private readonly IServiceProvider _provider;

        public ReadToolsSetup(IServiceProvider provider)
        {
            _provider = provider;
        }

        public void Configure(McpServerOptions options)
        {
            options.ToolCollection ??= new McpServerPrimitiveCollection<McpServerTool>();
            foreach (var type in new[] { typeof(PortarrTools), typeof(McpServerTools) })
            {
                foreach (var method in type.GetMethods().Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null))
                {
                    var toolType = type;
                    options.ToolCollection.Add(McpServerTool.Create(
                        method,
                        context => ActivatorUtilities.CreateInstance(context.Services ?? _provider, toolType),
                        ToolOptions(_provider)));
                }
            }
        }
    }

    /// <summary>The write tools and their instructions, when <see cref="McpOptions.WriteTools"/> is on.</summary>
    private sealed class CatalogToolsSetup : IConfigureOptions<McpServerOptions>
    {
        private readonly IServiceProvider _provider;

        public CatalogToolsSetup(IServiceProvider provider)
        {
            _provider = provider;
        }

        public void Configure(McpServerOptions options)
        {
            if (!_provider.GetRequiredService<IOptions<McpOptions>>().Value.WriteTools)
            {
                return;
            }

            options.ServerInstructions = Instructions + WriteInstructions;
            options.ToolCollection ??= new McpServerPrimitiveCollection<McpServerTool>();
            var target = _provider.GetRequiredService<CatalogTools>();
            foreach (var method in typeof(CatalogTools).GetMethods().Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null))
            {
                options.ToolCollection.Add(McpServerTool.Create(method, target, ToolOptions(_provider)));
            }
        }
    }

    /// <summary>Small answers: null fields are left out.</summary>
    internal static JsonSerializerOptions ResponseJson { get; } =
        new(McpJsonUtilities.DefaultOptions) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>
    /// How every tool is built, so the tests build them the same way. The answers leave out null fields, so the output
    /// schema must not require them: a client that checks an answer against the schema would reject all of it.
    /// </summary>
    internal static McpServerToolCreateOptions ToolOptions(IServiceProvider? services) =>
        new()
        {
            Services = services,
            SerializerOptions = ResponseJson,
            SchemaCreateOptions = new AIJsonSchemaCreateOptions { TransformSchemaNode = (_, node) => WithoutRequiredNullables(node) },
        };

    private static JsonNode WithoutRequiredNullables(JsonNode node)
    {
        if (node is JsonObject { } schema && schema["properties"] is JsonObject properties && schema["required"] is JsonArray required)
        {
            for (var i = required.Count - 1; i >= 0; i--)
            {
                if (required[i] is { } name && properties[name.GetValue<string>()] is JsonObject property && AllowsNull(property))
                {
                    required.RemoveAt(i);
                }
            }

            if (required.Count == 0)
            {
                schema.Remove("required");
            }
        }

        return node;
    }

    private static bool AllowsNull(JsonObject schema) =>
        schema["type"] switch
        {
            JsonArray types => types.Any(t => t?.GetValue<string>() == "null"),
            JsonValue value => value.GetValue<string>() == "null",
            _ => schema["anyOf"] is JsonArray any && any.Any(a => a is JsonObject option && AllowsNull(option)),
        };

    /// <summary>Whether a request targets the MCP endpoint (for the request log and the SPA fallback).</summary>
    public static bool IsMcpRequest(HttpContext context) => context.Request.Path.StartsWithSegments(Path, StringComparison.OrdinalIgnoreCase);
}
