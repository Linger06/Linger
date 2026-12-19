using System.Runtime.Versioning;
using Linger.Ldap.ActiveDirectory;
using Linger.Ldap.Contracts;
using Microsoft.Extensions.Logging;
using Moq;

namespace Linger.Ldap.UnitTests;

[SupportedOSPlatform("windows")]
public class AdLdapClientTests
{
    [Theory]
    [InlineData("alice", "EXAMPLE", @"EXAMPLE\alice")]
    [InlineData(@"EXAMPLE\alice", "", null)]
    [InlineData(@"EXAMPLE\alice", "OTHER", null)]
    [InlineData(@"EXAMPLE\alice", "EXAMPLE", @"EXAMPLE\alice")]
    [InlineData(@"example\alice", "EXAMPLE", @"EXAMPLE\alice")]
    [InlineData("alice@example.com", "EXAMPLE", @"EXAMPLE\alice")]
    [InlineData(@"CN=Alice\, A,DC=example,DC=com", "EXAMPLE", null)]
    [InlineData("alice", "", null)]
    public void BuildFallbackPrincipalName_RequiresAVerifiedDomainPrefix(string login, string domain, string? expected)
    {
        var client = new AdLdapClient(new LdapConfig { Url = "dc01.example.test", Domain = domain });

        Assert.Equal(expected, client.BuildFallbackPrincipalName(login, "alice"));
    }

    [Theory]
    [InlineData(@"EXAMPLE\alice", "alice", true)]
    [InlineData(@"EXAMPLE\Alice", "alice", true)]
    [InlineData(@"EXAMPLE\bob", "alice", false)]
    [InlineData(@"EXAMPLE\", "alice", false)]
    public void IsCanonicalAccountMatch_RequiresTheResolvedSamAccountName(string canonical, string samAccountName, bool expected)
    {
        Assert.Equal(expected, AdLdapClient.IsCanonicalAccountMatch(canonical, samAccountName));
    }

    [Theory]
    [InlineData(@"EXAMPLE\alice", @"example\Alice", true)]
    [InlineData(@"EXAMPLE\alice", @"OTHER\alice", false)]
    [InlineData(@"EXAMPLE\alice", null, false)]
    public void IsSameAuthenticatedIdentity_RequiresTheBoundPrincipal(string expected, string? actual, bool isSame)
    {
        Assert.Equal(isSame, AdLdapClient.IsSameAuthenticatedIdentity(expected, actual, []));
    }

    [Fact]
    public void IsSameAuthenticatedIdentity_MatchesSidReturnedByRootDse()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "SecurityIdentifier requires Windows.");

        var expectedSid = new System.Security.Principal.SecurityIdentifier("S-1-5-21-1-2-3-1000");
        var expectedSidBytes = new byte[expectedSid.BinaryLength];
        expectedSid.GetBinaryForm(expectedSidBytes, 0);

        Assert.True(AdLdapClient.IsSameAuthenticatedIdentity(@"EXAMPLE\alice", expectedSid.Value, expectedSidBytes));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData(@"OTHER\alice", false)]
    [InlineData(@"EXAMPLE\alice", true)]
    public void IsAuthenticatedIdentityAcceptable_SkipsUnreadablePrincipalName(string? actual, bool expected)
    {
        Assert.Equal(expected, AdLdapClient.IsAuthenticatedIdentityAcceptable(@"EXAMPLE\alice", actual, []));
    }

    [Theory]
    [InlineData("ValidateCredentials", unchecked((int)0x8007052E), true)]
    [InlineData("ValidateCredentials", unchecked((int)0x8007203A), false)]
    [InlineData("ReadControllerMetadata", unchecked((int)0x8007052E), false)]
    [InlineData("ReadDomainSid", unchecked((int)0x8007052E), false)]
    [InlineData("ResolveIdentity", unchecked((int)0x8007052E), false)]
    [InlineData("ReadProfile", unchecked((int)0x8007052E), false)]
    public void IsUserCredentialFailure_RequiresUserBindAndLogonFailure(string stage, int errorCode, bool expected)
    {
        Assert.Equal(expected, AdLdapClient.IsUserCredentialFailure(stage, errorCode));
    }

    [Theory]
    [InlineData("ResolveIdentity", unchecked((int)0x80072023), true)]
    [InlineData("ResolveIdentity", unchecked((int)0x8007052E), false)]
    [InlineData("ValidateCredentials", unchecked((int)0x80072023), false)]
    [InlineData("ReadProfile", unchecked((int)0x80072023), false)]
    public void IsIdentitySearchLimitExceeded_RequiresIdentitySearchAndSizeLimit(string stage, int errorCode, bool expected)
    {
        Assert.Equal(expected, AdLdapClient.IsIdentitySearchLimitExceeded(stage, errorCode));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("dc02.example.test")]
    [InlineData("dc01")]
    public void EnsurePinnedController_MissingOrDifferentName_Throws(string? reportedName)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var client = new AdLdapClient(new LdapConfig { Url = "dc01.example.test" });

        Assert.Throws<InvalidOperationException>(() => client.EnsurePinnedController("dc01.example.test", reportedName, "ReadControllerMetadata"));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public void ValidateUser_WithIpAddress_ThrowsConfigurationError(string server)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var client = new AdLdapClient(new LdapConfig { Url = server });

        Assert.Throws<InvalidOperationException>(() => client.ValidateUser("alice", "password"));
    }

    [Theory]
    [InlineData("dc01.example.test:389")]
    [InlineData("dc01.example.test:636")]
    public void ValidateUser_WithPort_ThrowsConfigurationError(string server)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var client = new AdLdapClient(new LdapConfig { Url = server });

        var exception = Assert.Throws<InvalidOperationException>(() => client.ValidateUser("alice", "password"));

        Assert.Contains("without a port", exception.Message);
    }

    [Theory]
    [InlineData("LDAPS://dc01.example.test", false, true)]
    [InlineData("ldaps://dc01.example.test", false, true)]
    [InlineData("LDAP://dc01.example.test", false, false)]
    [InlineData("LDAPS://dc01.example.test", true, true)]
    public void Constructor_HonorsExplicitLdapsScheme(string url, bool configuredSecurity, bool expectedSecurity)
    {
        var client = new AdLdapClient(new LdapConfig { Url = url, Security = configuredSecurity });

        Assert.Equal(expectedSecurity, client.SecurityEnabled);
    }

    [Fact]
    public void ValidateUser_WithIpAddress_LogsDiagnosticReason()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var logger = new Mock<ILogger<AdLdapClient>>();
        var client = new AdLdapClient(new LdapConfig { Url = "127.0.0.1" }, logger.Object);

        Assert.Throws<InvalidOperationException>(() => client.ValidateUser("alice", "password"));

        logger.Verify(log => log.Log(
            LogLevel.Error,
            It.IsAny<EventId>(),
            It.Is<It.IsAnyType>((state, type) => (Convert.ToString(state, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty).Contains("is not a DNS hostname")),
            It.IsAny<Exception?>(),
            It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    [Fact]
    public void ValidateUser_WithIpAddress_DoesNotLogPassword()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        const string password = "password-that-must-not-appear-in-logs";
        var logger = new Mock<ILogger<AdLdapClient>>();
        var client = new AdLdapClient(new LdapConfig { Url = "127.0.0.1" }, logger.Object);

        Assert.Throws<InvalidOperationException>(() => client.ValidateUser("alice", password));

        Assert.DoesNotContain(logger.Invocations, invocation =>
            invocation.Method.Name == nameof(ILogger.Log) &&
            (invocation.Arguments[2]?.ToString() ?? string.Empty).Contains(password, StringComparison.Ordinal));
    }
}
