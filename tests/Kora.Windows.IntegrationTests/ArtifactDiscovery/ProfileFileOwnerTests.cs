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
            // Entra ID accounts have no account domain SID, so vary the current SID's final part instead.
            "other-user" => new(user.Value[..user.Value.LastIndexOf('-')] + (user.Value.EndsWith("-999999", StringComparison.Ordinal) ? "-999998" : "-999999")),
            _ => null,
        };

        ProfileFileOwner.IsTrusted(sid, user).Should().Be(trusted);
    }
}
