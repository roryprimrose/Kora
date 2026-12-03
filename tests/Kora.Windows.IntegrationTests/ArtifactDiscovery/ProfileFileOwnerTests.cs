using System.Security.Principal;

using AwesomeAssertions;

using Kora.Windows.Artifacts;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

public sealed class ProfileFileOwnerTests
{
    [Theory]
    [InlineData("user", true)]
    [InlineData("administrators", true)]
    [InlineData("system", true)]
    [InlineData("everyone", false)]
    [InlineData("other-user", false)]
    [InlineData("unknown", false)]
    public void Profile_files_rewritten_elevated_are_trusted_but_other_accounts_are_not(string owner, bool trusted)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User!;
        SecurityIdentifier? sid = owner switch
        {
            "user" => user,
            "administrators" => new(WellKnownSidType.BuiltinAdministratorsSid, null),
            "system" => new(WellKnownSidType.LocalSystemSid, null),
            "everyone" => new(WellKnownSidType.WorldSid, null),
            "other-user" => new(user.AccountDomainSid + "-999999"),
            _ => null,
        };

        ProfileFileOwner.IsTrusted(sid, user).Should().Be(trusted);
    }
}
