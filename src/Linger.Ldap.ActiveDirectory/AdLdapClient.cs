using System.DirectoryServices;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.DirectoryServices.ActiveDirectory;
#if NET5_0_OR_GREATER
using System.Runtime.Versioning;
#endif
using Linger.Extensions.Core;
using Linger.Ldap.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Linger.Ldap.ActiveDirectory;

#if NET5_0_OR_GREATER
[SupportedOSPlatform("windows")]
#endif
public sealed class AdLdapClient : IActiveDirectoryClient, IActiveDirectoryCredentialValidator
{
    private readonly LdapConfig _ldapConfig;
    private readonly ILogger<AdLdapClient> _logger;

    // 惰性解析：域控自动发现是网络 I/O，不在构造函数中执行，避免拖慢或阻断 DI 容器启动。
    // PublicationOnly 不缓存初始化异常，避免一次瞬时网络故障导致客户端实例永久不可用。
    private readonly Lazy<string> _url;

    private const int LogonFailureHResult = unchecked((int)0x8007052E); // ERROR_LOGON_FAILURE
    private const int SizeLimitExceededHResult = unchecked((int)0x80072023); // LDAP_SIZELIMIT_EXCEEDED
    private const string StageResolveServer = "ResolveServer";
    private const string StageReadControllerMetadata = "ReadControllerMetadata";
    private const string StageReadDomainSid = "ReadDomainSid";
    private const string StageResolveIdentity = "ResolveIdentity";
    private const string StageValidateCredentials = nameof(ValidateCredentials);
    private const string StageReadProfile = "ReadProfile";
    private const string ObjectSid = "objectSid";
    private const string PrincipalName = "msDS-PrincipalName";
    private const string SamAccountName = "sAMAccountName";
    private const string DnsHostName = "dnsHostName";
    private const string DefaultNamingContext = "defaultNamingContext";
    private const string DefaultUserSearchFilterTemplate = "(&(objectCategory=person)(objectClass=user)(|(samAccountName={0})(userPrincipalName={0})(mail={0})(displayName={0})))";
    private const string LdapSchemePrefix = "LDAP://";
    private const string LdapsSchemePrefix = "LDAPS://";

    /// <summary>
    /// Initializes a client that discovers the current domain controller on first use.
    /// </summary>
    /// <remarks>
    /// Construction does not access the network. Use a configured constructor when credentials,
    /// a search base, a custom filter, LDAPS, or a result limit must be specified.
    /// </remarks>
    public AdLdapClient()
        : this(new LdapConfig
        {
            Url = string.Empty,
            Domain = string.Empty,
            SearchBase = string.Empty,
            SearchFilter = string.Empty
        })
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AdLdapClient"/> class.
    /// If <see cref="LdapConfig.Url"/> is not configured, the domain controller will be automatically
    /// discovered on first use (not during construction).
    /// </summary>
    /// <param name="ldapConfig">The LDAP configuration.</param>
    /// <param name="logger">Optional logger instance. If null, <see cref="NullLogger{T}"/> is used.</param>
    /// <exception cref="ArgumentNullException">Thrown when ldapConfig is null.</exception>
    public AdLdapClient(LdapConfig ldapConfig, ILogger<AdLdapClient>? logger = null)
    {
        _logger = logger ?? NullLogger<AdLdapClient>.Instance;
        var configSnapshot = new LdapConfig(ldapConfig);
        if (!configSnapshot.Security && IsLdapsUrl(configSnapshot.Url))
        {
            configSnapshot.Security = true;
            _logger.LogWarning("LDAP Url uses the LDAPS scheme while Security is false; enabling SSL to honor the configured scheme");
        }

        LdapHelper.ValidateConfig(configSnapshot);
        _ldapConfig = configSnapshot;
        _url = new Lazy<string>(
            () =>
            {
                if (!_ldapConfig.Url.IsNullOrEmpty())
                {
                    return _ldapConfig.Url;
                }

                _logger.LogInformation("LDAP Url not configured, attempting automatic domain controller discovery");
                var domainController = GetDomainController();
                _logger.LogInformation("Discovered domain controller: {DomainController}", domainController);

                return domainController;
            },
            LazyThreadSafetyMode.PublicationOnly);
    }

    /// <summary>
    /// Gets whether the client uses TLS for directory connections.
    /// </summary>
    internal bool SecurityEnabled => _ldapConfig.Security;

    private static bool IsLdapsUrl(string? url) =>
        url is not null && url.TrimStart().StartsWith(LdapsSchemePrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance from configured options.
    /// </summary>
    /// <param name="ldapOptions">The LDAP options.</param>
    /// <param name="logger">Optional logger instance.</param>
    public AdLdapClient(IOptions<LdapConfig> ldapOptions, ILogger<AdLdapClient>? logger = null)
        : this(ldapOptions?.Value ?? throw new ArgumentNullException(nameof(ldapOptions)), logger)
    {
    }

    /// <summary>
    /// Gets a certain user on Active Directory
    /// </summary>
    /// <param name="userName">The username to get</param>
    /// <param name="ldapCredentials">Optional LDAP credentials for binding</param>
    /// <param name="searchBase">Optional specific OU to search in. If null, uses default from config</param>
    /// <returns>Returns the user information if found; otherwise, null</returns>
    public LdapUserInfo? FindUser(string userName, LdapCredentials? ldapCredentials = null, string? searchBase = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);

        _logger.LogDebug("Finding user {UserName} in Active Directory", userName);

        var searchFilter = BuildUserSearchFilter(userName, exactMatch: true);
        var users = SearchUsersByFilter(searchFilter, ldapCredentials, searchBase);

        var adUserInfo = users.FirstOrDefault();
        if (adUserInfo is null)
        {
            _logger.LogDebug("User {UserName} not found in Active Directory", userName);
            return null;
        }

        return adUserInfo;
    }

    /// <summary>
    /// Falls back to the configured credentials when none are supplied explicitly.
    /// </summary>
    private LdapCredentials? ResolveCredentials(LdapCredentials? ldapCredentials)
    {
        LdapHelper.ValidateCredentials(ldapCredentials);
        if (ldapCredentials is not null)
        {
            return ldapCredentials;
        }

        var configured = _ldapConfig.Credentials;
        if (configured is not null && configured.BindDn.IsNotNullOrEmpty() && configured.BindCredentials.IsNotNullOrEmpty())
        {
            return configured;
        }

        return null;
    }

    /// <summary>
    /// Gets users by keyword or identity.
    /// </summary>
    /// <param name="userName">Keyword or identity to search (e.g., account, UPN, email, display name)</param>
    /// <param name="ldapCredentials">Optional LDAP credentials for binding</param>
    /// <param name="searchBase">Optional specific OU to search in. If null, uses default from config</param>
    /// <returns>Collection of matching users</returns>
    public IReadOnlyList<LdapUserInfo> GetUsers(string userName, LdapCredentials? ldapCredentials = null, string? searchBase = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);

        var searchFilter = BuildUserSearchFilter(userName, exactMatch: false);
        return SearchUsersByFilter(searchFilter, ldapCredentials, searchBase);
    }

    /// <summary>
    /// Searches users by raw LDAP filter with provider-agnostic contract.
    /// </summary>
    /// <param name="filter">Raw LDAP filter expression</param>
    /// <param name="ldapCredentials">Optional LDAP credentials for binding</param>
    /// <param name="searchBase">Optional specific OU to search in. If null, uses default from config</param>
    /// <returns>Collection of matching users</returns>
    public IReadOnlyList<LdapUserInfo> SearchUsersByFilter(string filter, LdapCredentials? ldapCredentials = null, string? searchBase = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filter);

        ldapCredentials = ResolveCredentials(ldapCredentials);
        using var directoryEntry = CreateDirectoryEntry(ldapCredentials, searchBase);
        using var directorySearcher = new DirectorySearcher(directoryEntry)
        {
            SearchScope = SearchScope.Subtree,
            PageSize = Math.Min(1000, _ldapConfig.MaxResults),
            SizeLimit = _ldapConfig.MaxResults,
            Filter = filter
        };

        if (_ldapConfig.Attributes.IsNotNull())
        {
            foreach (var property in _ldapConfig.Attributes)
            {
                directorySearcher.PropertiesToLoad.Add(property);
            }
        }

        using var collection = directorySearcher.FindAll();
        IReadOnlyList<LdapUserInfo> users = collection.ToLdapUsersInfo();
        return users;
    }

    /// <inheritdoc />
    public bool ValidateCredentials(string userName, string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentException.ThrowIfNullOrEmpty(password);

        using var root = new DirectoryEntry(BuildLdapPath("RootDSE"), BuildBindUserName(userName), password,
            GetAuthenticationFlags(_ldapConfig.Security) & ~AuthenticationTypes.ServerBind);
        try
        {
            // DirectoryEntry 惰性绑定，不需要读取用户或域对象。
            _ = root.NativeObject;
            return true;
        }
        catch (COMException ex) when (ex.ErrorCode == LogonFailureHResult)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public (bool IsValid, LdapUserInfo? LdapUserInfo) ValidateUser(string userName, string password, string? searchBase = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userName);
        ArgumentException.ThrowIfNullOrEmpty(password);

        _logger.LogDebug("Validating user {UserName} against Active Directory", userName);
        var stage = StageResolveServer;
        var host = string.Empty;
        try
        {
            host = ResolveValidatedHost();
            var flags = GetAuthenticationFlags(_ldapConfig.Security);
            var service = ResolveCredentials(null);
            var serviceName = BuildBindUserName(service?.BindDn);
            var serverPath = $"{LdapSchemePrefix}{host}/";
            stage = StageReadControllerMetadata;
            using var root = new DirectoryEntry(serverPath + "RootDSE", serviceName, service?.BindCredentials, flags);
            root.RefreshCache([DnsHostName, DefaultNamingContext]);
            EnsurePinnedController(host, root.Properties[DnsHostName].Value as string, stage);

            if (root.Properties[DefaultNamingContext].Value is not string domainDn || string.IsNullOrWhiteSpace(domainDn))
            {
                _logger.LogError("Active Directory controller {Server} did not return a default naming context", host);
                throw new InvalidOperationException("The controller did not return a default naming context.");
            }

            stage = StageReadDomainSid;
            using var domain = new DirectoryEntry(serverPath + domainDn, serviceName, service?.BindCredentials, flags);
            domain.RefreshCache([ObjectSid]);
            if (domain.Properties[ObjectSid].Value is not byte[] { Length: > 0 } domainSid)
            {
                _logger.LogError("Active Directory domain SID is unavailable from controller {Server}", host);
                throw new InvalidOperationException("The domain SID is unavailable.");
            }

            var scope = searchBase ?? _ldapConfig.SearchBase;
            var path = serverPath + (string.IsNullOrWhiteSpace(scope) ? domainDn : scope);
            using var searchRoot = new DirectoryEntry(path, serviceName, service?.BindCredentials, flags);
            var login = BuildBindUserName(userName)!;

            stage = StageResolveIdentity;
            var identity = ResolveIdentity(searchRoot, login, domainSid, host);
            if (identity is null)
            {
                return (false, null);
            }

            stage = StageValidateCredentials;
            if (!AuthenticateUser(serverPath, identity.Value.Canonical, password, flags, host, identity.Value.Sid))
            {
                return (false, null);
            }

            stage = StageReadProfile;
            var profile = ReadProfile(searchRoot, identity.Value.Sid, identity.Value.SamAccountName);
            if (profile is null)
            {
                return (false, null);
            }

            _logger.LogDebug("Active Directory user validation succeeded");

            return (true, profile);
        }
        catch (COMException ex) when (IsUserCredentialFailure(stage, ex.ErrorCode))
        {
            _logger.LogDebug("Active Directory credentials rejected for {UserName} on server {Server}", userName, host);

            return (false, null);
        }
        catch (COMException ex) when (IsIdentitySearchLimitExceeded(stage, ex.ErrorCode))
        {
            _logger.LogDebug("Active Directory user validation failed: identity search exceeded the result limit on server {Server}", host);

            return (false, null);
        }
        catch (COMException ex)
        {
            _logger.LogError(ex, "Active Directory validation failed during {Stage} on server {Server} with error code {ErrorCode}",
                stage, host, ex.ErrorCode);
            throw;
        }
        catch (ActiveDirectoryOperationException ex)
        {
            _logger.LogError(ex, "Active Directory validation failed during {Stage} on server {Server} with error code {ErrorCode}",
                stage, host, ex.ErrorCode);
            throw;
        }
    }

    private string ResolveValidatedHost()
    {
        var host = NormalizeServer(_url.Value);
        if (Uri.CheckHostName(host) != UriHostNameType.Dns)
        {
            _logger.LogError("Active Directory server {Server} is not a DNS hostname without a port", host);
            throw new InvalidOperationException("Active Directory validation requires a DNS hostname without a port.");
        }

        return host;
    }

    private (string Canonical, byte[] Sid, string SamAccountName)? ResolveIdentity(DirectoryEntry searchRoot, string login, byte[] domainSid, string host)
    {
        var (attribute, value) = ParseIdentity(login);
        var identityFilter = $"({attribute}={LdapHelper.EscapeFilterValue(value)})";
        using var identitySearch = CreateIdentitySearcher(searchRoot, identityFilter, [ObjectSid, SamAccountName]);
        using var matches = identitySearch.FindAll();
        if (matches.Count != 1)
        {
            _logger.LogDebug("Active Directory user validation failed: identity search returned {MatchCount} matches; expected exactly one", matches.Count);

            return null;
        }

        if (matches[0].Properties[ObjectSid] is not { Count: 1 } sids || sids[0] is not byte[] sid)
        {
            _logger.LogDebug("Active Directory user validation failed: the matched identity has no readable object SID");

            return null;
        }

        if (!IsInControllerDomain(sid, domainSid))
        {
            _logger.LogDebug("Active Directory user validation failed: the matched identity is outside the controller domain");

            return null;
        }

        if (matches[0].Properties[SamAccountName] is not { Count: 1 } samNames || samNames[0] is not string sam)
        {
            _logger.LogDebug("Active Directory user validation failed: the matched identity has no unique sAMAccountName");

            return null;
        }

        var principalName = TryReadIdentityPrincipalName(searchRoot, identityFilter, host);
        var canonical = principalName ?? BuildFallbackPrincipalName(login, sam);
        if (canonical is null || !CanValidateIdentity(login, canonical) || !IsCanonicalAccountMatch(canonical, sam))
        {
            _logger.LogDebug("Active Directory user validation failed: the resolved principal name does not match the requested identity");

            return null;
        }

        return (canonical, sid, sam);
    }

    // msDS-PrincipalName 是可选增强信息：属性缺失或以 COMException 拒绝读取时都返回 null，交由回退逻辑处理。
    private string? TryReadIdentityPrincipalName(DirectoryEntry searchRoot, string identityFilter, string host)
    {
        try
        {
            using var principalSearch = CreateIdentitySearcher(searchRoot, identityFilter, [PrincipalName]);
            using var matches = principalSearch.FindAll();
            if (matches.Count == 1 && matches[0].Properties[PrincipalName] is { Count: 1 } names && names[0] is string principal)
            {
                return principal;
            }

            return null;
        }
        catch (COMException ex)
        {
            _logger.LogWarning(ex, "Active Directory user validation could not read msDS-PrincipalName during {Stage} on server {Server} with error code {ErrorCode}; using the fallback principal name",
                StageResolveIdentity, host, ex.ErrorCode);

            return null;
        }
    }

    private bool AuthenticateUser(string serverPath, string canonical, string password, AuthenticationTypes flags, string host, byte[] sid)
    {
        using var userRoot = new DirectoryEntry(serverPath + "RootDSE", canonical, password, flags);
        userRoot.RefreshCache([DnsHostName]);
        EnsurePinnedController(host, userRoot.Properties[DnsHostName].Value as string, StageValidateCredentials);

        var authenticatedPrincipal = TryReadAuthenticatedPrincipalName(userRoot, host);
        if (string.IsNullOrEmpty(authenticatedPrincipal))
        {
            // msDS-PrincipalName 不可读时跳过该属性比对；绑定已使用解析并校验过的账号完成。
            _logger.LogDebug("Active Directory user validation could not read the authenticated principal name; skipping the identity comparison");
        }

        if (!IsAuthenticatedIdentityAcceptable(canonical, authenticatedPrincipal, sid))
        {
            _logger.LogDebug("Active Directory user validation failed: the authenticated principal does not match the resolved user");

            return false;
        }

        return true;
    }

    private string? TryReadAuthenticatedPrincipalName(DirectoryEntry userRoot, string host)
    {
        try
        {
            userRoot.RefreshCache([PrincipalName]);
            if (userRoot.Properties[PrincipalName] is { Count: 1 } names && names[0] is string principal)
            {
                return principal;
            }

            return null;
        }
        catch (COMException ex)
        {
            _logger.LogWarning(ex, "Active Directory user validation could not read msDS-PrincipalName from the authenticated connection during {Stage} on server {Server} with error code {ErrorCode}; skipping the identity comparison",
                StageValidateCredentials, host, ex.ErrorCode);

            return null;
        }
    }

    internal static bool IsAuthenticatedIdentityAcceptable(string expectedPrincipal, string? authenticatedPrincipal, byte[] expectedSid) =>
        string.IsNullOrEmpty(authenticatedPrincipal)
        || IsSameAuthenticatedIdentity(expectedPrincipal, authenticatedPrincipal, expectedSid);

    private LdapUserInfo? ReadProfile(DirectoryEntry searchRoot, byte[] sid, string samAccountName)
    {
        var encodedSid = "\\" + BitConverter.ToString(sid).Replace("-", "\\");
        using var profileSearch = CreateIdentitySearcher(searchRoot,
            $"(&(objectSid={encodedSid})(sAMAccountName={LdapHelper.EscapeFilterValue(samAccountName)}))", _ldapConfig.Attributes);
        using var profiles = profileSearch.FindAll();

        if (profiles.Count != 1)
        {
            _logger.LogDebug("Active Directory user validation failed: profile search returned {ProfileCount} matches; expected exactly one", profiles.Count);

            return null;
        }

        return profiles.ToLdapUsersInfo()[0];
    }

    // 查询账号也可能收到相同的登录错误，只有用户绑定阶段才能将其归为凭据拒绝。
    internal static bool IsUserCredentialFailure(string stage, int errorCode) =>
        stage == StageValidateCredentials && errorCode == LogonFailureHResult;

    // 身份查询设置 SizeLimit=2；超过时部分 ADSI 版本抛 LDAP_SIZELIMIT_EXCEEDED，同样应视为身份不唯一而非目录故障。
    internal static bool IsIdentitySearchLimitExceeded(string stage, int errorCode) =>
        stage == StageResolveIdentity && errorCode == SizeLimitExceededHResult;

    internal void EnsurePinnedController(string host, string? dnsHostName, string stage)
    {
        if (!IsPinnedController(host, dnsHostName))
        {
            _logger.LogError("Active Directory server {Server} does not match controller DNS name {DnsHostName} during {Stage}",
                host, dnsHostName, stage);
            throw new InvalidOperationException("The configured server does not match the controller DNS hostname.");
        }
    }

    internal static AuthenticationTypes GetAuthenticationFlags(bool tls) => AuthenticationTypes.ServerBind | AuthenticationTypes.Secure |
        (tls ? AuthenticationTypes.SecureSocketsLayer : AuthenticationTypes.Signing | AuthenticationTypes.Sealing);

    internal static bool IsPinnedController(string host, string? dnsHostName) =>
        string.Equals(host, dnsHostName, StringComparison.OrdinalIgnoreCase);

    internal static bool IsInControllerDomain(byte[] sid, byte[] domainSid) =>
        new SecurityIdentifier(sid, 0).AccountDomainSid?.Equals(new SecurityIdentifier(domainSid, 0)) == true;

    internal static DirectorySearcher CreateIdentitySearcher(DirectoryEntry root, string identityFilter, string[]? attributes) => new(root,
        $"(&(objectCategory=person)(objectClass=user){identityFilter})", attributes, SearchScope.Subtree)
    {
        SizeLimit = 2,
        ReferralChasing = ReferralChasingOption.None,
        DerefAlias = DereferenceAlias.Never
    };

    internal static (string Attribute, string Value) ParseIdentity(string login)
    {
        if (ContainsCharacter(login, '='))
        {
            return (LdapUserType.Dn, login);
        }

        var separator = login.IndexOf('\\');
        if (separator >= 0)
        {
            return (LdapUserType.SamAccountName, login.Substring(separator + 1));
        }

        return ContainsCharacter(login, '@') ? (LdapUserType.Upn, login) : (LdapUserType.SamAccountName, login);
    }

    private static bool ContainsCharacter(string value, char character)
    {
#if NETCOREAPP2_1_OR_GREATER
        return value.Contains(character);
#else
        return value.IndexOf(character) >= 0;
#endif
    }

    internal string? BuildFallbackPrincipalName(string login, string samAccountName)
    {
        var (attribute, _) = ParseIdentity(login);
        if (attribute == LdapUserType.Dn)
        {
            _logger.LogDebug("Active Directory user validation cannot use the principal-name fallback for a distinguished-name login");

            return null;
        }

        if (ContainsCharacter(login, '\\'))
        {
            var separator = login.IndexOf('\\');
            var prefix = login.Substring(0, separator);
            if (string.IsNullOrWhiteSpace(_ldapConfig.Domain)
                || !string.Equals(prefix, _ldapConfig.Domain, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogDebug("Active Directory user validation cannot use the principal-name fallback for an unverified domain prefix");

                return null;
            }
        }
        else if (string.IsNullOrWhiteSpace(_ldapConfig.Domain))
        {
            _logger.LogDebug("Active Directory user validation cannot use the principal-name fallback without a configured domain");

            return null;
        }

        return BuildBindUserName(samAccountName);
    }

    internal static bool IsCanonicalAccountMatch(string canonical, string samAccountName)
    {
        var separator = canonical.LastIndexOf('\\');

        return separator >= 0
            && separator < canonical.Length - 1
            && string.Equals(canonical.Substring(separator + 1), samAccountName, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsSameAuthenticatedIdentity(string expectedPrincipal, string? authenticatedPrincipal, byte[] expectedSid)
    {
        if (authenticatedPrincipal is null || authenticatedPrincipal.Length == 0)
        {
            return false;
        }

        if (string.Equals(expectedPrincipal, authenticatedPrincipal, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!authenticatedPrincipal.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return new SecurityIdentifier(authenticatedPrincipal).Equals(new SecurityIdentifier(expectedSid, 0));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static bool CanValidateIdentity(string login, string? canonical)
    {
        var separator = canonical?.IndexOf('\\') ?? -1;
        if (separator <= 0 || separator == canonical!.Length - 1 || separator != canonical.LastIndexOf('\\'))
        {
            return false;
        }

        return ParseIdentity(login).Attribute != LdapUserType.SamAccountName ||
            string.Equals(login, ContainsCharacter(login, '\\') ? canonical : canonical.Substring(separator + 1), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Discovers the domain controller for the current domain.
    /// </summary>
    /// <returns>The domain controller hostname, e.g., "DC01.contoso.com"</returns>
    public static string GetDomainController()
    {
        var directoryContext = new DirectoryContext(DirectoryContextType.Domain);
        using var domainController = DomainController.FindOne(directoryContext);
        return domainController.Name;
    }

    private DirectoryEntry CreateDirectoryEntry(LdapCredentials? ldapCredentials, string? searchBase = null)
    {
        var effectiveSearchBase = searchBase ?? _ldapConfig.SearchBase;
        var ldapPath = BuildLdapPath(effectiveSearchBase);
        var authenticationTypes = AuthenticationTypes.Secure;

        if (_ldapConfig.Security)
        {
            authenticationTypes |= AuthenticationTypes.SecureSocketsLayer;
        }

        if (ldapCredentials is null)
        {
            return new DirectoryEntry(ldapPath, null, null, authenticationTypes);
        }

        return new DirectoryEntry(ldapPath, BuildBindUserName(ldapCredentials.BindDn), ldapCredentials.BindCredentials, authenticationTypes);
    }

    private string BuildLdapPath(string? searchBase)
    {
        // ADSI 只识别 "LDAP://" 提供程序前缀（没有 "LDAPS:" 提供程序）；
        // SSL 由 AuthenticationTypes.SecureSocketsLayer 启用，而不是通过路径前缀。
        var normalizedServer = NormalizeServer(_url.Value);

        if (searchBase.IsNullOrWhiteSpace())
        {
            return $"{LdapSchemePrefix}{normalizedServer}";
        }

        return $"{LdapSchemePrefix}{normalizedServer}/{searchBase}";
    }

    private static string NormalizeServer(string server)
    {
        var normalizedServer = server.IsNullOrWhiteSpace()
            ? string.Empty
            : server.Trim();

        if (normalizedServer.StartsWith(LdapSchemePrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalizedServer = normalizedServer.Substring(LdapSchemePrefix.Length);
        }
        else if (normalizedServer.StartsWith(LdapsSchemePrefix, StringComparison.OrdinalIgnoreCase))
        {
            normalizedServer = normalizedServer.Substring(LdapsSchemePrefix.Length);
        }

        return normalizedServer.TrimEnd('/');
    }

    private string BuildUserSearchFilter(string userName, bool exactMatch)
    {
        var filter = LdapHelper.BuildUserSearchFilter(userName, exactMatch, _ldapConfig.SearchFilter, DefaultUserSearchFilterTemplate, out var usedFallback);
        if (usedFallback)
        {
            _logger.LogWarning(
                "Invalid LDAP SearchFilter format: {SearchFilter}. Falling back to default filter.",
                _ldapConfig.SearchFilter);
        }

        return filter;
    }

    private string? BuildBindUserName(string? bindDn) => LdapHelper.BuildBindUserName(bindDn, _ldapConfig.Domain);

    /// <summary>
    /// Checks if user exists in LDAP directory
    /// </summary>
    /// <param name="userName">Username to check</param>
    /// <param name="searchBase">Optional specific OU to search in. If null, uses default from config</param>
    /// <returns>True if user exists; otherwise, false</returns>
    public bool UserExists(string userName, string? searchBase = null) => FindUser(userName, searchBase: searchBase) is not null;
}
