namespace Linger.Ldap.Contracts;

/// <summary>
/// Defines synchronous operations backed by the Windows Active Directory APIs.
/// </summary>
public interface IActiveDirectoryClient
{
    /// <summary>
    /// Validates user credentials against Active Directory.
    /// </summary>
    /// <param name="userName">Username to validate.</param>
    /// <param name="password">Password to validate.</param>
    /// <param name="searchBase">Optional specific OU to search in.</param>
    /// <returns>True with the unique verified profile on success. Credential, identity, or scope rejection returns false and null.</returns>
    /// <exception cref="ArgumentException">The user name is blank or the password is empty.</exception>
    /// <exception cref="InvalidOperationException">The controller address, reported name, or required domain metadata is invalid.</exception>
    /// <exception cref="System.Runtime.InteropServices.COMException">A directory operation failed, including a failed search-account bind or account errors such as locked, disabled, or expired passwords.</exception>
    /// <remarks>Controller discovery failures propagate and are not cached. A valid password alone is not sufficient.</remarks>
    (bool IsValid, LdapUserInfo? LdapUserInfo) ValidateUser(
        string userName,
        string password,
        string? searchBase = null);

    /// <summary>
    /// Finds a user in Active Directory.
    /// </summary>
    /// <param name="userName">Username to find.</param>
    /// <param name="ldapCredentials">Optional LDAP credentials for binding.</param>
    /// <param name="searchBase">Optional specific OU to search in.</param>
    /// <returns>User information if found; otherwise null.</returns>
    LdapUserInfo? FindUser(
        string userName,
        LdapCredentials? ldapCredentials = null,
        string? searchBase = null);

    /// <summary>
    /// Gets users by keyword or identity.
    /// </summary>
    /// <param name="userName">Keyword or identity to search.</param>
    /// <param name="ldapCredentials">Optional LDAP credentials for binding.</param>
    /// <param name="searchBase">Optional specific OU to search in.</param>
    /// <returns>Collection of matching users.</returns>
    IReadOnlyList<LdapUserInfo> GetUsers(
        string userName,
        LdapCredentials? ldapCredentials = null,
        string? searchBase = null);

    /// <summary>
    /// Searches users by a raw LDAP filter.
    /// </summary>
    /// <param name="filter">Raw LDAP filter expression.</param>
    /// <param name="ldapCredentials">Optional LDAP credentials for binding.</param>
    /// <param name="searchBase">Optional specific OU to search in.</param>
    /// <returns>Collection of matching users.</returns>
    IReadOnlyList<LdapUserInfo> SearchUsersByFilter(
        string filter,
        LdapCredentials? ldapCredentials = null,
        string? searchBase = null);

    /// <summary>
    /// Checks if a user exists in Active Directory.
    /// </summary>
    /// <param name="userName">Username to check.</param>
    /// <param name="searchBase">Optional specific OU to search in.</param>
    /// <returns>True if the user exists; otherwise false.</returns>
    bool UserExists(string userName, string? searchBase = null);
}

/// <summary>Checks credentials without reading a profile or authorizing access to an OU.</summary>
public interface IActiveDirectoryCredentialValidator
{
    /// <summary>Checks the supplied credentials over a protected connection.</summary>
    /// <returns>True on a successful bind; false for invalid credentials. Transport failures propagate.</returns>
    /// <remarks>This path does not pin the controller or verify the resolved identity or profile. Use
    /// <see cref="IActiveDirectoryClient.ValidateUser"/> when those checks are required.</remarks>
    bool ValidateCredentials(string userName, string password);
}
