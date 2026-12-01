using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Portarr.Core.Accounts;
using Portarr.Core.Configuration;
using Portarr.Http.Authentication;

namespace Portarr.Api.V1.Accounts;

/// <summary>
/// Users, for those whose role holds <c>users.manage</c> (V7, D-93). Nobody can change their own role or disable or delete
/// their own account, and the last enabled Admin cannot be demoted, disabled or deleted.
/// </summary>
[ApiController]
[Authorize(Policy = Permissions.UsersManage)]
[Authorize(Policy = AuthenticationServiceCollectionExtensions.SessionPolicyName)]
[Route("api/v1/users")]
[Produces("application/json")]
public sealed class UsersController : ControllerBase
{
    private const int MaxActivity = 200;

    private readonly IAccountService _accounts;
    private readonly IApiKeyService _apiKeys;
    private readonly IAuthAuditLog _audit;
    private readonly TimeProvider _timeProvider;
    private readonly IOptions<McpOAuthOptions> _oauth;

    public UsersController(IAccountService accounts, IApiKeyService apiKeys, IAuthAuditLog audit, TimeProvider timeProvider, IOptions<McpOAuthOptions> oauth)
    {
        _accounts = accounts;
        _apiKeys = apiKeys;
        _audit = audit;
        _timeProvider = timeProvider;
        _oauth = oauth;
    }

    /// <summary>The users, by name.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<UserResource>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<UserResource>> ListAsync(CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        return (await _accounts.ListUsersAsync(cancellationToken)).Select(u => u.ToResource(now, _oauth.Value.Issuer)).ToList();
    }

    /// <summary>Creates a user with a role and an initial password.</summary>
    /// <response code="201">Created.</response>
    /// <response code="400">The user name, the password or the role is not acceptable.</response>
    /// <response code="409">That user name is taken.</response>
    [HttpPost]
    [ProducesResponseType<UserResource>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAsync(UserCreateRequest request, CancellationToken cancellationToken)
    {
        var result = await _accounts.CreateUserAsync(Actor(), request.Username, request.DisplayName, request.Password, request.RoleId, cancellationToken);
        return result.Succeeded ? Created($"/api/v1/users/{result.Value!.Id}", result.Value.ToResource(_timeProvider.GetUtcNow(), _oauth.Value.Issuer)) : this.ToProblem(result);
    }

    /// <summary>
    /// Changes the display name, the role, whether the account is disabled (a disabled user's sessions and keys stop working)
    /// and/or the identity provider's user linked to it for OAuth on <c>/mcp</c> (D-136).
    /// </summary>
    /// <response code="400">An invalid field, or a subject to link while OAuth is not configured.</response>
    /// <response code="403">Your own role or state.</response>
    /// <response code="409">It would leave no enabled Admin, or that identity is linked to another user.</response>
    [HttpPut("{id:int}")]
    [ProducesResponseType<UserResource>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAsync(int id, UserUpdateRequest request, CancellationToken cancellationToken)
    {
        var linking = !string.IsNullOrWhiteSpace(request.ExternalSubject);
        if (linking && !_oauth.Value.IsEnabled)
        {
            return this.ToProblem(AccountResult<AccountUser>.Fail(AccountError.Invalid, "OAuth is not configured (PORTARR__MCP__OAUTH__AUTHORITY and PORTARR__MCP__OAUTH__RESOURCE): there is no identity provider to link to."));
        }

        // The link is checked before anything is written, so a refused link leaves the other fields as they were.
        if (linking && await _accounts.CheckExternalIdentityAsync(id, _oauth.Value.Issuer!, request.ExternalSubject!, cancellationToken) is { } refused)
        {
            return this.ToProblem(refused);
        }

        var result = await _accounts.UpdateUserAsync(Actor(), id, request.DisplayName, request.RoleId, request.Disabled, cancellationToken);
        if (result.Succeeded && request.ExternalSubject is not null)
        {
            result = await _accounts.SetExternalIdentityAsync(Actor(), id, linking ? _oauth.Value.Issuer : null, request.ExternalSubject, cancellationToken);
        }

        return result.Succeeded ? Ok(result.Value!.ToResource(_timeProvider.GetUtcNow(), _oauth.Value.Issuer)) : this.ToProblem(result);
    }

    /// <summary>Sets a new password; the user's sessions end and their API keys and chat tokens are revoked.</summary>
    [HttpPost("{id:int}/password")]
    [ProducesResponseType<UserResource>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetPasswordAsync(int id, PasswordResetRequest request, CancellationToken cancellationToken)
    {
        var result = await _accounts.ResetPasswordAsync(Actor(), id, request.Password, cancellationToken);
        return result.Succeeded ? Ok(result.Value!.ToResource(_timeProvider.GetUtcNow(), _oauth.Value.Issuer)) : this.ToProblem(result);
    }

    /// <summary>Deletes a user, their API keys and their sessions.</summary>
    /// <response code="403">Your own account.</response>
    /// <response code="409">It would leave no enabled Admin.</response>
    [HttpDelete("{id:int}")]
    [ProducesResponseType<UserResource>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var result = await _accounts.DeleteUserAsync(Actor(), id, cancellationToken);
        return result.Succeeded ? Ok(result.Value!.ToResource(_timeProvider.GetUtcNow(), _oauth.Value.Issuer)) : this.ToProblem(result);
    }

    /// <summary>A user's API keys, newest first (prefix, scope, dates; never the key), for a user manager who suspects one leaked.</summary>
    /// <response code="404">No such user.</response>
    [HttpGet("{id:int}/keys")]
    [ProducesResponseType<IReadOnlyList<ApiKeyResource>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListKeysAsync(int id, CancellationToken cancellationToken)
    {
        if (await _accounts.GetUserAsync(id, cancellationToken) is null)
        {
            return NotFound();
        }

        var now = _timeProvider.GetUtcNow();
        return Ok((await _apiKeys.ListAsync(id, cancellationToken)).Select(k => k.ToResource(now)).ToList());
    }

    /// <summary>Revokes a key of that user; it stops working at once and the revocation is audited.</summary>
    /// <response code="404">No such key for that user.</response>
    [HttpDelete("{id:int}/keys/{keyId:int}")]
    [ProducesResponseType<ApiKeyResource>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeKeyAsync(int id, int keyId, CancellationToken cancellationToken)
    {
        var result = await _apiKeys.RevokeForAsync(Actor(), id, keyId, cancellationToken);
        return result.Succeeded ? Ok(result.Value!.ToResource(_timeProvider.GetUtcNow())) : this.ToProblem(result);
    }

    /// <summary>The latest events of the accounts, newest first: sign-ins and failures, changes to users, roles and keys. Never a password or a key.</summary>
    /// <param name="limit">How many, 1 to 200 (default 200).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    [HttpGet("activity")]
    [ProducesResponseType<IReadOnlyList<AuthActivityResource>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<AuthActivityResource>> GetActivityAsync(int limit = MaxActivity, CancellationToken cancellationToken = default)
    {
        var entries = await _audit.ReadAsync(Math.Clamp(limit, 1, MaxActivity), cancellationToken);
        return entries.Select(e => new AuthActivityResource(e.At, e.Event, e.Actor, e.Subject, e.Detail, e.Client)).ToList();
    }

    private AccountActor Actor() => User.ToActor(this.Client());
}
