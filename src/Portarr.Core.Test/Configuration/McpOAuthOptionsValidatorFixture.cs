using Portarr.Core.Configuration;

namespace Portarr.Core.Test.Configuration;

/// <summary>OAuth on the MCP endpoint (D-136): off unless both addresses are set, and then safe ones, or startup fails.</summary>
public sealed class McpOAuthOptionsValidatorFixture
{
    private const string Authority = "https://idp.homelab.example/realms/home";
    private const string Resource = "https://portarr-mcp.homelab.example/mcp";

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(Authority, Resource, true)]
    [InlineData(Authority, null, false)]
    [InlineData(null, Resource, false)]
    [InlineData("http://localhost:8080/realms/home", "http://127.0.0.1:8484/mcp", true)]
    [InlineData("http://idp.homelab.example/realms/home", Resource, false)]
    [InlineData(Authority, "http://portarr-mcp.homelab.example/mcp", false)]
    [InlineData(Authority, "https://portarr-mcp.homelab.example/", false)]
    [InlineData(Authority, "https://portarr-mcp.homelab.example/mcp?x=1", false)]
    [InlineData("realms/home", Resource, false)]
    public void should_accept_both_safe_addresses_or_neither(string? authority, string? resource, bool valid)
    {
        Validate(new McpOAuthOptions { Authority = authority, Resource = resource }).Succeeded.Should().Be(valid);
    }

    [Theory]
    [InlineData("portarr-mcp", true)]
    [InlineData("", false)]
    [InlineData("two scopes", false)]
    [InlineData("quote\"d", false)]
    public void should_take_one_scope_name(string scope, bool valid)
    {
        Validate(new McpOAuthOptions { Authority = Authority, Resource = Resource, Scope = scope }).Succeeded.Should().Be(valid);
    }

    [Fact]
    public void should_compare_the_issuer_without_a_trailing_slash_and_be_off_until_set()
    {
        new McpOAuthOptions { Authority = Authority + "/", Resource = Resource }.Issuer.Should().Be(Authority);
        new McpOAuthOptions { Authority = Authority }.IsEnabled.Should().BeFalse();
        new McpOAuthOptions().Issuer.Should().BeNull();
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(McpOAuthOptions options) => new McpOAuthOptionsValidator().Validate(null, options);
}
