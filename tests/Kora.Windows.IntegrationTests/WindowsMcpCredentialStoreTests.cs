using System.Text;

using AwesomeAssertions;

using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Mcp;

namespace Kora.Windows.IntegrationTests;

public sealed class WindowsMcpCredentialStoreTests
{
    private const string ServerId = "workspace/github";
    private const string AccessToken = "access-token-sentinel-7f3c";
    private const string RefreshToken = "refresh-token-sentinel-91ab";

    [WindowsFact]
    public void Saved_sign_in_round_trips_protected_without_plaintext_or_server_id_on_disk()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        var credential = Credential();

        store.Write(credential);

        store.Exists(ServerId).Should().BeTrue();
        store.Read(ServerId).Should().Be(credential);
        var file = Directory.GetFiles(CredentialDirectory(fixture)).Should().ContainSingle().Subject;
        Path.GetFileName(file).Should().NotContain("github");
        var bytes = File.ReadAllBytes(file);
        foreach (var secret in new[] { AccessToken, RefreshToken, ServerId, "client-sentinel" })
        {
            bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(secret)).Should().Be(-1);
            bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(secret)).Should().Be(-1);
        }
    }

    [WindowsFact]
    public void Missing_sign_in_reads_as_absent_and_deleting_it_succeeds()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);

        store.Exists(ServerId).Should().BeFalse();
        store.Read(ServerId).Should().BeNull();
        store.Delete(ServerId);
        Directory.Exists(CredentialDirectory(fixture)).Should().BeFalse();
    }

    [WindowsFact]
    public void Replacing_a_sign_in_keeps_only_the_latest_value_and_no_temporary_files()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        store.Write(Credential());
        var replacement = Credential() with
        {
            Tokens = Credential().Tokens with { AccessToken = "replacement-token", RefreshToken = null },
        };

        store.Write(replacement);

        store.Read(ServerId).Should().Be(replacement);
        Directory.GetFiles(CredentialDirectory(fixture)).Should().ContainSingle();
    }

    [WindowsFact]
    public void Sign_ins_for_different_servers_are_independent()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        var other = Credential() with { ServerId = "user/other" };
        store.Write(Credential());
        store.Write(other);

        store.Delete(ServerId);

        store.Exists(ServerId).Should().BeFalse();
        store.Read(other.ServerId).Should().Be(other);
    }

    [WindowsFact]
    public void Damaged_sign_in_is_rejected_but_can_still_be_deleted()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        store.Write(Credential());
        var file = Directory.GetFiles(CredentialDirectory(fixture)).Single();
        var bytes = File.ReadAllBytes(file);
        bytes[^1] ^= 0xFF;
        File.WriteAllBytes(file, bytes);
        File.WriteAllBytes(Path.Combine(CredentialDirectory(fixture), $".{Path.GetFileName(file)}.orphan.tmp"), [1]);

        var read = () => store.Read(ServerId);

        read.Should().Throw<InvalidDataException>().Which.Message.Should().NotContain(AccessToken);
        store.Exists(ServerId).Should().BeTrue();
        store.Delete(ServerId);
        store.Exists(ServerId).Should().BeFalse();
        Directory.GetFiles(CredentialDirectory(fixture)).Should().BeEmpty();
    }

    [WindowsFact]
    public void Unknown_file_format_is_rejected()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        store.Write(Credential());
        var file = Directory.GetFiles(CredentialDirectory(fixture)).Single();
        File.WriteAllText(file, "{\"accessToken\":\"x\"}");

        var read = () => store.Read(ServerId);

        read.Should().Throw<InvalidDataException>();
    }

    [WindowsFact]
    public void Sign_in_copied_to_another_server_slot_is_rejected()
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        var other = Credential() with { ServerId = "user/other" };
        store.Write(other);
        var otherFile = Directory.GetFiles(CredentialDirectory(fixture)).Single();
        store.Write(Credential());
        var targetFile = Directory.GetFiles(CredentialDirectory(fixture))
            .Single(path => !string.Equals(path, otherFile, StringComparison.OrdinalIgnoreCase));
        File.Copy(otherFile, targetFile, overwrite: true);

        var read = () => store.Read(ServerId);

        read.Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("empty server id")]
    [InlineData("http destination")]
    [InlineData("empty account")]
    [InlineData("empty secret reference")]
    [InlineData("empty access token")]
    [InlineData("empty refresh token")]
    [InlineData("oversized access token")]
    [InlineData("empty client id")]
    [InlineData("missing expiry")]
    [InlineData("cross-origin token endpoint")]
    [InlineData("http issuer")]
    public void Invalid_sign_in_is_not_saved(string defect)
    {
        using var fixture = new OwnedStorageFixture();
        var store = new WindowsMcpCredentialStore(fixture);
        var valid = Credential();
        var tokens = valid.Tokens;
        var invalid = defect switch
        {
            "empty server id" => valid with { ServerId = " " },
            "http destination" => valid with { Destination = new Uri("http://mcp.example.com/mcp") },
            "empty account" => valid with { AccountId = Guid.Empty },
            "empty secret reference" => valid with { SecretReference = Guid.Empty },
            "empty access token" => valid with { Tokens = tokens with { AccessToken = "" } },
            "empty refresh token" => valid with { Tokens = tokens with { RefreshToken = "" } },
            "oversized access token" => valid with
            {
                Tokens = tokens with { AccessToken = new string('a', WindowsMcpCredentialStore.MaximumTokenLength + 1) },
            },
            "empty client id" => valid with { Tokens = tokens with { ClientId = "" } },
            "missing expiry" => valid with { Tokens = tokens with { ExpiresAt = default } },
            "cross-origin token endpoint" => valid with
            {
                Tokens = tokens with { TokenEndpoint = new Uri("https://other.example.com/token") },
            },
            "http issuer" => valid with { Tokens = tokens with { Issuer = new Uri("http://login.example.com/") } },
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        var write = () => store.Write(invalid);

        write.Should().Throw<InvalidDataException>().Which.Message.Should().NotContain(AccessToken);
        Directory.Exists(CredentialDirectory(fixture)).Should().BeFalse();
    }

    private static string CredentialDirectory(OwnedStorageFixture fixture) =>
        Path.Combine(fixture.LocalRoot, "Mcp", "Credentials");

    private static McpStoredCredential Credential() => new(
        ServerId,
        new Uri("https://mcp.example.com/mcp"),
        new Guid("6f0a3c52-1e2f-4d8b-9a41-1b6c2d7e8f90"),
        new Guid("0b1c2d3e-4f50-6172-8394-a5b6c7d8e9f0"),
        new McpOAuthTokens(
            AccessToken,
            RefreshToken,
            new DateTimeOffset(2027, 1, 2, 3, 4, 5, TimeSpan.Zero),
            "client-sentinel",
            new Uri("https://login.example.com/tenant"),
            new Uri("https://login.example.com/tenant/oauth2/token")));
}
