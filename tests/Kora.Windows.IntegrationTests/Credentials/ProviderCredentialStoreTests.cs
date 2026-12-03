using System.Text;
using AwesomeAssertions;
using Kora.Windows.Credentials;

namespace Kora.Windows.IntegrationTests.Credentials;

public sealed class ProviderCredentialStoreTests
{
    private const string Secret = "synthetic-not-a-secret";

    [Fact]
    public void Record_round_trips_every_field_and_never_prints_secrets()
    {
        var expires = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
        var record = new ProviderCredentialRecord(Secret, "octocat", expires, "synthetic-refresh", expires.AddMonths(6));
        var parsed = ProviderCredentialRecord.Parse(record.Serialize());
        parsed.Secret.Should().Be(Secret);
        parsed.Subject.Should().Be("octocat");
        parsed.SecretExpiresAt.Should().Be(expires);
        parsed.RefreshSecret.Should().Be("synthetic-refresh");
        parsed.RefreshExpiresAt.Should().Be(expires.AddMonths(6));
        parsed.ToString().Should().Be("ProviderCredentialRecord");
        var minimal = ProviderCredentialRecord.Parse(new ProviderCredentialRecord(Secret).Serialize());
        minimal.Subject.Should().BeNull();
        minimal.RefreshSecret.Should().BeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":2,"secret":"x"}""")]
    [InlineData("""{"version":1,"secret":"x","secret":"y"}""")]
    [InlineData("""{"version":1,"secret":"x","unknown":true}""")]
    [InlineData("""{"version":1,"secret":7}""")]
    [InlineData("""{"version":1,"secret":"has space"}""")]
    [InlineData("""{"version":1,"secret":"x","secretExpiresAt":"tomorrow"}""")]
    [InlineData("""{"version":1,"secret":"x","secretExpiresAt":"2026-12-03T09:00:00+10:00"}""")]
    [InlineData("""{"version":1,"secret":"x","refreshSecret":"y"}""")]
    [InlineData("""{"version":1,"secret":"x","subject":""}""")]
    public void Malformed_saved_values_are_rejected_not_defaulted(string blob)
    {
        Action parse = () => ProviderCredentialRecord.Parse(Encoding.UTF8.GetBytes(blob));
        parse.Should().Throw<InvalidDataException>().WithMessage("The saved provider sign-in is malformed.");
    }

    [Fact]
    public void Oversized_values_cannot_be_created_or_saved()
    {
        Action secret = () => _ = new ProviderCredentialRecord(new string('x', 1025));
        secret.Should().Throw<InvalidDataException>();
        Action blob = () => ProviderCredentialRecord.Parse(new byte[ProviderCredentialRecord.MaximumBlobBytes + 1]);
        blob.Should().Throw<InvalidDataException>();
        var large = new ProviderCredentialRecord(new string('x', 1024), new string('é', 256),
            DateTimeOffset.UnixEpoch, new string('r', 1024), DateTimeOffset.UnixEpoch);
        large.Invoking(value => value.Serialize()).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Windows_credential_manager_saves_replaces_reads_and_deletes_only_its_own_target()
    {
        var store = new WindowsCredentialManagerStore("Kora.Tests/" + Guid.NewGuid().ToString("N") + "/");
        try
        {
            store.TargetName(ProviderCredentialSlot.Claude).Should().EndWith("/Claude");
            store.Read(ProviderCredentialSlot.Claude).Should().BeNull();
            store.Delete(ProviderCredentialSlot.Claude).Should().BeFalse();
            store.Write(ProviderCredentialSlot.Claude, new(Secret));
            store.Write(ProviderCredentialSlot.Claude, new(Secret + "-replaced", "subject"));
            var saved = store.Read(ProviderCredentialSlot.Claude)!;
            saved.Secret.Should().Be(Secret + "-replaced");
            saved.Subject.Should().Be("subject");
            new WindowsCredentialManagerStore().TargetName(ProviderCredentialSlot.Claude).Should().Be("Kora/Provider/Claude");
            store.Delete(ProviderCredentialSlot.Claude).Should().BeTrue();
            store.Read(ProviderCredentialSlot.Claude).Should().BeNull();
        }
        finally { store.Delete(ProviderCredentialSlot.Claude); }
    }
}
