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
