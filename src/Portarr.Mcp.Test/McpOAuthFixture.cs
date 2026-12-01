using Microsoft.AspNetCore.Http;
using Portarr.Core.Configuration;
using Portarr.Mcp.OAuth;

namespace Portarr.Mcp.Test;

/// <summary>
/// OAuth on the MCP endpoint (D-136): which bearer goes to the token handler, and what the metadata and its address say.
/// The round trips are in the integration tests (McpOAuthFixture).
/// </summary>
public sealed class McpOAuthFixture
{
    private const string Jwt = "eyJhbGciOiJSUzI1NiJ9.eyJzdWIiOiJhIn0.c2lnbmF0dXJl";

    private static readonly McpOAuthOptions Options = new()
    {
        Authority = "https://idp.homelab.example/realms/home/",
        Resource = "https://portarr-mcp.homelab.example/mcp",
    };

    [Theory]
    [InlineData("Bearer " + Jwt, null, true)]
    [InlineData("bearer " + Jwt, null, true)]
    [InlineData("Bearer ptr_0123456789abcdef0123456789abcdef", null, false)]
    [InlineData("Bearer ptc_0123456789abcdef", null, false)]
    [InlineData("Bearer aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null, false)]
    [InlineData("Bearer eyJ.only-two-parts", null, false)]
    [InlineData("Basic " + Jwt, null, false)]
    [InlineData("Bearer " + Jwt, "ptr_0123456789abcdef0123456789abcdef", false)]
    [InlineData(null, null, false)]
    public void should_send_only_a_jwt_bearer_to_the_token_handler(string? authorization, string? apiKey, bool jwt)
    {
        var context = new DefaultHttpContext();
        if (authorization is not null)
        {
            context.Request.Headers.Authorization = authorization;
        }

        if (apiKey is not null)
        {
            context.Request.Headers["X-Api-Key"] = apiKey;
        }

        McpOAuth.HasJwt(context.Request).Should().Be(jwt);
    }

    [Fact]
    public void should_publish_the_resource_its_issuer_and_its_scope()
    {
        var metadata = McpOAuth.Metadata(Options);

        metadata.Resource.Should().Be("https://portarr-mcp.homelab.example/mcp");
        metadata.AuthorizationServers.Should().Equal("https://idp.homelab.example/realms/home");
        metadata.ScopesSupported.Should().Equal("portarr-mcp");
        metadata.BearerMethodsSupported.Should().Equal("header");
    }

    [Theory]
    [InlineData("https://portarr-mcp.homelab.example/mcp", "https://portarr-mcp.homelab.example/.well-known/oauth-protected-resource/mcp")]
    [InlineData("https://homelab.example:8443/portarr/mcp/", "https://homelab.example:8443/.well-known/oauth-protected-resource/portarr/mcp")]
    public void should_place_the_metadata_on_the_resource_origin_followed_by_its_path(string resource, string expected)
    {
        McpOAuth.MetadataUri(new McpOAuthOptions { Authority = Options.Authority, Resource = resource }).Should().Be(expected);
    }
}
