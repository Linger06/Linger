# Linger.Ldap.Contracts

> Breaking changes and 2.0 migration notes are documented in the [Linger migration guide](../Linger/MIGRATION.md).

Core contracts and shared models for LDAP operations in .NET applications.

## Introduction

Linger.Ldap.Contracts exposes separate contracts for the capabilities actually provided by each LDAP implementation. `ILdapClient` represents native asynchronous LDAP operations, while `IActiveDirectoryClient` represents the synchronous Windows Active Directory APIs.

## Supported Frameworks

- .NET 10.0
- .NET 9.0
- .NET 8.0
- .NET Standard 2.0

## What This Package Contains

- `ILdapClient` interface for native asynchronous LDAP operations
- `IActiveDirectoryClient` interface for synchronous Windows Active Directory operations
- `LdapConfig` and `LdapCredentials` configuration models
- `LdapUserInfo` unified user profile model

## ASP.NET Core Integration

### Configure Services

Register the contract matching the selected provider. Both may be registered when an application uses both providers.

```csharp
using Linger.Ldap.Contracts;

public void ConfigureServices(IServiceCollection services)
{
    services.Configure<LdapConfig>(Configuration.GetSection("LdapConfig"));

    services.AddScoped<ILdapClient, Linger.Ldap.Novell.NovellLdapClient>();
    services.AddScoped<IActiveDirectoryClient, Linger.Ldap.ActiveDirectory.AdLdapClient>();
    services.AddScoped<ILdapCredentialValidator, Linger.Ldap.Novell.NovellLdapClient>();
    services.AddScoped<IActiveDirectoryCredentialValidator, Linger.Ldap.ActiveDirectory.AdLdapClient>();
}
```

### appsettings.json Example

```json
{
  "LdapConfig": {
    "Url": "dc01.example.com",
    "Domain": "example",
    "SearchBase": "DC=example,DC=com",
    "SearchFilter": "(&(objectClass=user)(|(sAMAccountName={0})(userPrincipalName={0})(mail={0})))",
    "Security": true,
    "MaxResults": 1000,
    "Credentials": {
      "BindDn": "serviceaccount",
      "BindCredentials": "password"
    },
    "Attributes": [
      "displayName",
      "mail",
      "sAMAccountName",
      "userPrincipalName",
      "telephoneNumber",
      "department"
    ]
  }
}
```

## Usage Examples

### Validate User Credentials

```csharp
public class AuthenticationService
{
    private readonly ILdapClient _ldap;

    public AuthenticationService(ILdapClient ldap)
    {
        _ldap = ldap;
    }

    public async Task<bool> AuthenticateUserAsync(
        string username,
        string password,
        CancellationToken cancellationToken = default)
    {
        var (isValid, userInfo) = await _ldap.ValidateUserAsync(
            username,
            password,
            cancellationToken: cancellationToken);

        if (isValid && userInfo is not null)
        {
            Console.WriteLine($"User {userInfo.DisplayName} authenticated successfully.");
            return true;
        }

        return false;
    }
}
```

### Find and Search Users

```csharp
public class UserService
{
    private readonly ILdapClient _ldap;

    public UserService(ILdapClient ldap)
    {
        _ldap = ldap;
    }

    public async Task<LdapUserInfo?> GetUserInfoAsync(
        string username,
        CancellationToken cancellationToken = default)
    {
        return await _ldap.FindUserAsync(
            username,
            cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<LdapUserInfo>> SearchUsersAsync(
        string searchTerm,
        CancellationToken cancellationToken = default)
    {
        return await _ldap.GetUsersAsync(
            searchTerm,
            cancellationToken: cancellationToken);
    }

    public async Task<bool> CheckUserExistsAsync(
        string username,
        CancellationToken cancellationToken = default)
    {
        return await _ldap.UserExistsAsync(
            username,
            cancellationToken: cancellationToken);
    }
}
```

### Search in a Specific OU with Custom Bind Credentials

```csharp
var ldapCredentials = new LdapCredentials
{
    BindDn = "readonly.user",
    BindCredentials = "ReadonlyPassword123!"
};

var users = await _ldap.GetUsersAsync(
    "alice",
    ldapCredentials: ldapCredentials,
    searchBase: "OU=Sales,DC=example,DC=com",
    cancellationToken: cancellationToken);
```

### Advanced Filter Search (Cross-Provider)

```csharp
var advancedFilter = "(&(objectClass=person)(department=IT)(mail=*))";

var users = await _ldap.SearchUsersByFilterAsync(
    advancedFilter,
    searchBase: "DC=example,DC=com",
    cancellationToken: cancellationToken);
```

## Cancellation Support

All `ILdapClient` operations accept `CancellationToken`, and the Novell provider forwards cancellation to its native asynchronous LDAP calls. `IActiveDirectoryClient` is intentionally synchronous because `System.DirectoryServices` does not provide asynchronous search operations.

`FindUserAsync` and `GetUsersAsync` reject blank usernames, and `SearchUsersByFilterAsync` rejects blank filters. Use an explicit raw LDAP filter when a broad query is intentional.

```csharp
public async Task<bool> ValidateUserWithTimeoutAsync(
    ILdapCredentialValidator ldap,
    string username,
    string password,
    int timeoutSeconds = 5)
{
    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));

    try
    {
        return await ldap.ValidateCredentialsAsync(
            username,
            password,
            cancellationToken: cts.Token);
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine("LDAP validation timed out.");
        return false;
    }
}
```

## Core Interfaces

```csharp
public interface ILdapClient
{
    Task<(bool IsValid, LdapUserInfo? LdapUserInfo)> ValidateUserAsync(
        string userName,
        string password,
        string? searchBase = null,
        CancellationToken cancellationToken = default);

    Task<LdapUserInfo?> FindUserAsync(
        string userName,
        LdapCredentials? ldapCredentials = null,
        string? searchBase = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LdapUserInfo>> GetUsersAsync(
        string userName,
        LdapCredentials? ldapCredentials = null,
        string? searchBase = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LdapUserInfo>> SearchUsersByFilterAsync(
        string filter,
        LdapCredentials? ldapCredentials = null,
        string? searchBase = null,
        CancellationToken cancellationToken = default);

    Task<bool> UserExistsAsync(
        string userName,
        string? searchBase = null,
        CancellationToken cancellationToken = default);
}
```

## Core Models

### LdapConfig

```csharp
public class LdapConfig
{
    public string Url { get; set; } = null!;
    public bool Security { get; set; }
    public string Domain { get; set; } = null!;
    public LdapCredentials? Credentials { get; set; }
    public string SearchBase { get; set; } = null!;
    public string SearchFilter { get; set; } = null!;
    public string[]? Attributes { get; set; }
    public int MaxResults { get; set; } = 1000;
}
```

`IActiveDirectoryClient` exposes the corresponding operations as `ValidateUser`, `FindUser`, `GetUsers`, `SearchUsersByFilter`, and `UserExists` without `Task` or `CancellationToken`.

Providers take an independent snapshot of `LdapConfig`, including `Credentials` and `Attributes`, during client construction. Later changes to the source configuration do not affect an existing client; create a new client to apply new configuration.

### LdapUserInfo (Commonly Used Fields)

- `DisplayName`
- `SamAccountName`
- `Upn`
- `Dn`
- `Email`
- `Department`
- `Title`
- `MemberOf`
- `ProxyAddresses`
- `OtherTelephone`
- `Status`

`MemberOf`, `ProxyAddresses`, and `OtherTelephone` are string arrays because LDAP can return multiple values for these attributes.

## Error Behavior

Invalid arguments and configuration are rejected before use. Search-operation connection, TLS, bind, and directory-server failures are surfaced as exceptions; an empty result means that the query completed successfully without matching users. For profile validation a correct password alone is insufficient. An unresolved, ambiguous, unreadable or out-of-scope identity does not authenticate: `(false, null)`. Do not retry via a business lookup to obtain an authenticated profile. Business queries retain their configured filters, wildcard searches and result limits.

AD `ValidateUser` returns `(false, null)` for `0x8007052E` during the user credential bind, and for a non-unique identity search (including `LDAP_SIZELIMIT_EXCEEDED`). The same logon error for the search account, and account authentication errors such as locked, disabled, or expired passwords, propagate. Other directory operation failures also propagate; controller discovery failures are not cached and are logged before propagating. Invalid controller addresses (including hostnames with a port), hostname mismatches, or missing domain metadata throw `InvalidOperationException`.

For password-only checks use AD `IActiveDirectoryCredentialValidator.ValidateCredentials` or Novell `ILdapCredentialValidator.ValidateCredentialsAsync`. Neither requires a pinned controller, Who Am I, or profile read access, and neither checks OU or group membership. For OU restrictions or a verified profile, keep `ValidateUser` / `ValidateUserAsync`; never fall back to password-only validation on failure.

`LdapConfig.Security` defaults to `false`. AD validates with signed and sealed Negotiate by default; a `LDAPS://` prefix on `Url` automatically enables `Security`. Novell requires explicit `Security = true` and a trusted LDAPS certificate for all user and service-account password binds. With `false` it only allows passwordless anonymous queries.

## Supported Implementations

- [Linger.Ldap.ActiveDirectory](../Linger.Ldap.ActiveDirectory/): implementation optimized for Microsoft Active Directory
- [Linger.Ldap.Novell](../Linger.Ldap.Novell/): cross-platform implementation based on Novell.Directory.Ldap
