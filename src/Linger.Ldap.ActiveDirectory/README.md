# Linger.Ldap.ActiveDirectory

> Breaking changes and 2.0 migration notes are documented in the [Linger migration guide](../Linger/MIGRATION.md).

An Active Directory focused LDAP client implementation based on System.DirectoryServices.

## Features

- Active Directory user authentication and validation
- Synchronous user lookup and search APIs matching the underlying Windows provider
- OU-scoped search support via `searchBase`
- Optional `Attributes` projection to limit returned fields
- LDAPS support via `LdapConfig.Security`
- Configurable `SearchFilter` for `FindUser` and `GetUsers`
- Advanced query via `IActiveDirectoryClient.SearchUsersByFilter`
- Optional domain controller auto-discovery when `LdapConfig.Url` is empty
- Parameterless construction for the current Windows domain
- Configurable `MaxResults` limit for each query

## Supported Frameworks

- .NET 10.0
- .NET 9.0
- .NET 8.0
- .NET Standard 2.0

## Installation

```shell
dotnet add package Linger.Ldap.ActiveDirectory
```

## Quick Start

```csharp
using Linger.Ldap.ActiveDirectory;
using Linger.Ldap.Contracts;

var config = new LdapConfig
{
    Url = "dc01.example.com",
    Domain = "example",
    SearchBase = "DC=example,DC=com",
    SearchFilter = "(&(objectClass=user)(sAMAccountName={0}))",
    Security = true,
    MaxResults = 1000,
    Credentials = new LdapCredentials
    {
        BindDn = "serviceAccount",
        BindCredentials = "SecurePassword123!"
    },
    Attributes =
    [
        "displayName",
        "sAMAccountName",
        "mail",
        "department",
        "memberOf"
    ]
};

var ldap = new AdLdapClient(config);
```

For the current Windows domain, configuration is optional:

```csharp
var ldap = new AdLdapClient();
```

The parameterless constructor performs no network I/O. It uses the current Windows identity and discovers a domain controller when the first LDAP operation starts.

For dependency injection, register `LdapConfig` with `services.Configure<LdapConfig>(...)` and `AdLdapClient` as the `IActiveDirectoryClient` implementation. The client consumes `IOptions<LdapConfig>` directly.

## Usage

### Validate User Credentials

```csharp
var (isValid, userInfo) = ldap.ValidateUser("alice", "Password123!");

if (isValid && userInfo is not null)
{
    Console.WriteLine($"DisplayName: {userInfo.DisplayName}");
    Console.WriteLine($"Email: {userInfo.Email}");
}
```

#### ValidateUser Requirements

`ValidateUser` validates credentials, verifies the user identity, and reads a profile. Check each requirement before calling it.

1. **Valid arguments.** `userName` must contain non-whitespace characters and `password` must be non-null and non-empty. Plain account names are prefixed with the configured `Domain` as `DOMAIN\user`, so that setting must be a NetBIOS domain name (for example `EXAMPLE`, matching the domain prefix of `msDS-PrincipalName`), not a DNS domain name. Qualified names, UPNs, and distinguished names are preserved.
2. **The controller's actual DNS hostname.** Prefer a full hostname such as `dc01.example.com`. `Url` must be a DNS hostname without a `:port` matching `RootDSE.dnsHostName`, ignoring case. IP addresses are rejected, and domain names, aliases, or load balancers cannot substitute for the controller hostname. A `LDAPS://` prefix with `Security = false` enables `Security` and logs a warning. An empty `Url` discovers a controller in the current Windows domain and applies the same checks; discovery failures are not cached and are retried on the next call.
3. **Directory read access.** Configured `Credentials` supply the search identity, otherwise the current Windows identity is used. It must read `RootDSE.dnsHostName` and `defaultNamingContext`, the default domain's `objectSid`, and the matched user's `objectSid` and `sAMAccountName`. When the search identity can read the matched user's `msDS-PrincipalName`, it is used for binding and verification; if the attribute is missing or reading it throws `COMException`, the fallback in requirement 5 applies. After binding with the supplied user credentials, the authenticated connection compares `RootDSE.msDS-PrincipalName` when readable and skips that attribute comparison when it is missing or reading it throws `COMException`.
4. **A user inside the search subtree.** A non-null `searchBase` argument overrides `LdapConfig.SearchBase`. A final null, empty, or whitespace value selects the default domain naming context. `SearchScope.Subtree` recursively includes child OUs, so each child OU does not need separate configuration. Neither identity search follows referrals or searches other domains.
5. **One consistent identity.** Exactly one user must match inside the scope. Its SID must belong to the controller domain; when the authenticated connection exposes `RootDSE.msDS-PrincipalName`, it must also match the resolved account, and when the attribute is missing or reading it throws `COMException`, that attribute comparison is skipped. A supplied `DOMAIN\user` must match the resolved domain and account. If the search identity cannot read `msDS-PrincipalName` (missing attribute or `COMException`), the fallback uses `Domain\sAMAccountName` only when `Domain` is configured and matches any supplied prefix (or for plain/UPN logins); distinguished-name logins cannot use the fallback. Authentication uses internal identity filters. `SearchFilter` affects business queries and cannot impose additional login restrictions.
6. **A successful protected credential bind.** The resolved qualified account (from the user object attribute when readable, otherwise from the supplied domain and `sAMAccountName`) is validated through ADSI Negotiate on the same controller, whose hostname is checked again. `Security = false` enables signing and sealing. `Security = true` enables LDAPS and requires working TLS and certificate trust.
7. **One profile after validation.** The client searches the same controller and subtree again using the original SID and account and requires exactly one result. `Attributes` controls returned profile fields. Unreturned attributes may produce empty fields, and the client does not check that every requested attribute exists. Applications needing a display name or email must validate those fields separately.

#### Results and Exceptions

- Success returns `(true, userInfo)` with the verified identity's profile.
- An out-of-scope user, ambiguous or missing identity or profile (including `LDAP_SIZELIMIT_EXCEEDED` from the identity search), or SID or account mismatch returns `(false, null)`. The same result applies to `ERROR_LOGON_FAILURE` (`0x8007052E`) during the user credential bind.
- An invalid address (including a hostname with a port), a hostname mismatch on either controller check, or a missing default naming context or domain SID throws `InvalidOperationException`. For example, configuring `dc01` when the controller reports `dc01.example.com` triggers this exception.
- Other `COMException` instances and `ActiveDirectoryOperationException` from controller discovery are logged and rethrown unchanged. Examples include the same logon error for the search account, connection failures, directory errors while reading the profile, and user account errors such as locked, disabled, or expired passwords. Handle service failures separately and keep directory diagnostics out of user-facing messages.
- A null, empty, or whitespace username or a null or empty password throws an argument exception. Controller discovery failures propagate.
- `ValidateUser` does not authorize application roles or group membership. Applications must enforce those restrictions separately.
- Do not recover from failed validation with a business `FindUser` lookup or password-only fallback, as that may bypass required scope and identity checks.

For password-only checks use `IActiveDirectoryCredentialValidator.ValidateCredentials`. It does not read a profile, check OUs or groups, or require a pinned controller. Invalid credentials return `false`, while connection failures propagate. The Novell counterpart is `ILdapCredentialValidator.ValidateCredentialsAsync`, whose password binds require explicit `Security = true` and a trusted LDAPS certificate.

#### Diagnostic Logging

Pass an `ILogger<AdLdapClient>` to the constructor or provide it through dependency injection. Manually constructed clients without a logger use `NullLogger` and emit no logs.

Enable `Debug` for the client category in your application's logging configuration. The following example uses standard logging configuration.

```json
{
  "Logging": {
    "LogLevel": {
      "Linger.Ldap.ActiveDirectory.AdLdapClient": "Debug"
    }
  }
}
```

Validation logs distinguish hostname mismatches, unavailable domain metadata, unexpected identity counts, SID or account mismatches, and unexpected profile counts. Rethrown `COMException` instances and `ActiveDirectoryOperationException` from controller discovery are logged at `Error` with `Stage`, `Server`, and `ErrorCode`. Failures while reading the optional `msDS-PrincipalName` attribute are logged at `Warning` with `Stage`, `Server`, and `ErrorCode`, and validation continues with the fallback or skips the attribute comparison so permission denials can be distinguished from directory failures such as dropped connections. Stages after controller discovery are `ReadControllerMetadata`, `ReadDomainSid`, `ResolveIdentity`, `ValidateCredentials`, and `ReadProfile`; automatic discovery uses `ResolveServer`. The error code is the exception's HRESULT. A failed stage alone does not establish a password error.

Logs do not include passwords, search-account passwords, or profile contents. Existing logs include usernames and server names, and exception details may include directory information. Restrict log access and retention accordingly. Credential and identity rejections use `Debug`. Controller address, name, and domain metadata errors use `Error`.

### Find a Single User

```csharp
var user = ldap.FindUser("alice");

if (user is not null)
{
    Console.WriteLine($"SamAccountName: {user.SamAccountName}");
    Console.WriteLine($"DN: {user.Dn}");
}
```

### Search Users

```csharp
var users = ldap.GetUsers("alice");

foreach (var item in users)
{
    Console.WriteLine($"{item.DisplayName} ({item.Email})");
}
```

### Search in a Specific OU with Custom Bind Credentials

```csharp
var customCreds = new LdapCredentials
{
    BindDn = "readonly.user",
    BindCredentials = "ReadonlyPassword123!"
};

var usersInOu = ldap.GetUsers(
    "alice",
    ldapCredentials: customCreds,
    searchBase: "OU=Sales,DC=example,DC=com");
```

### Advanced Filter Search

```csharp
IActiveDirectoryClient ldapContract = ldap;

var users = ldapContract.SearchUsersByFilter(
    "(&(objectClass=person)(department=IT)(mail=*))",
    searchBase: "DC=example,DC=com");
```

## Notes

- This implementation is intended for Windows environments using `System.DirectoryServices`.
- In .NET 5+, the implementation is marked with `[SupportedOSPlatform("windows")]`.
- When `Security = true`, the client enables `AuthenticationTypes.SecureSocketsLayer` on the ADSI connection.
- `SearchFilter` is used by both `FindUser` and `GetUsers`; using `{0}` placeholder is recommended.
- `SearchUsersByFilter` provides raw-filter queries for Active Directory.
- Blank usernames and raw filters are rejected to prevent accidental full-directory searches.
- Operations are synchronous because `System.DirectoryServices` does not provide asynchronous search APIs.
- If `SearchFilter` format is invalid, the implementation falls back to a default user filter.
- Input value in user search is escaped before building LDAP filter to reduce malformed/injection risk.
- Bind username normalization supports existing `domain\\user`, UPN (`user@domain`), and full DN forms.
- If `LdapConfig.Url` is empty, Active Directory provider attempts domain controller auto-discovery.
- The parameterless constructor leaves `SearchBase` empty and searches from the discovered server root. `SearchBase` is not inferred; use configured construction to restrict the search scope.
- `MaxResults` must be greater than zero and limits each query; the default is `1000`.
- Configuration is snapshotted during client construction. Changes to the original `LdapConfig`, credentials, or attributes require a new client.
- Search-operation connection, bind, and directory-server failures throw exceptions. An empty list only means that no users matched.

## Key User Properties (LdapUserInfo)

- `DisplayName`, `SamAccountName`, `Upn`, `Dn`
- `Email`, `TelephoneNumber`, `Mobile`, `Department`, `Title`
- `Company`, `Manager`, `WhenCreated`, `Status`, `PwdLastSet`
- `MemberOf`, `ProxyAddresses`, `OtherTelephone`, `ProfilePath`, `HomeDirectory`, `ExtensionAttribute1`

`MemberOf`, `ProxyAddresses`, and `OtherTelephone` preserve LDAP multi-values as string arrays.

## Dependencies

- System.DirectoryServices
- System.DirectoryServices.AccountManagement
- Linger.Ldap.Contracts

## Related Packages

- [Linger.Ldap.Contracts](../Linger.Ldap.Contracts/): core LDAP interfaces and data models
- [Linger.Ldap.Novell](../Linger.Ldap.Novell/): cross-platform LDAP implementation based on Novell library

