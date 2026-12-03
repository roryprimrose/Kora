using System.Buffers;
using System.Text.Json;

namespace Kora.Windows.Credentials;

/// <summary>
/// One provider's persisted sign-in material. The type owns the bounded versioned blob format; instances never print,
/// log or audit their secrets.
/// </summary>
public sealed class ProviderCredentialRecord
{
    /// <summary>Windows Credential Manager <c>CRED_MAX_CREDENTIAL_BLOB_SIZE</c>.</summary>
    internal const int MaximumBlobBytes = 2560;
    private const int MaximumSecretLength = 1024;
    private const int MaximumSubjectLength = 256;
    private const int Version = 1;
    private static readonly JsonDocumentOptions Strict = new() { AllowDuplicateProperties = false, MaxDepth = 2 };

    public ProviderCredentialRecord(string secret, string? subject = null, DateTimeOffset? secretExpiresAt = null,
        string? refreshSecret = null, DateTimeOffset? refreshExpiresAt = null)
    {
        RequireSecret(secret);
        if (subject is not null && (subject.Length is 0 or > MaximumSubjectLength || subject.Any(char.IsControl)))
        { throw new InvalidDataException("A provider sign-in subject must be a bounded display value."); }
        if (refreshSecret is not null) { RequireSecret(refreshSecret); }
        if (refreshSecret is null != refreshExpiresAt is null
            || secretExpiresAt is { Offset.Ticks: not 0 } || refreshExpiresAt is { Offset.Ticks: not 0 })
        { throw new InvalidDataException("Provider sign-in expiry must be UTC and paired with its secret."); }
        Secret = secret;
        Subject = subject;
        SecretExpiresAt = secretExpiresAt;
        RefreshSecret = refreshSecret;
        RefreshExpiresAt = refreshExpiresAt;
    }

    internal string Secret { get; }
    public string? Subject { get; }
    public DateTimeOffset? SecretExpiresAt { get; }
    internal string? RefreshSecret { get; }
    public DateTimeOffset? RefreshExpiresAt { get; }

    public override string ToString() => nameof(ProviderCredentialRecord);

    internal byte[] Serialize()
    {
        var buffer = new ArrayBufferWriter<byte>(512);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("version", Version);
            writer.WriteString("secret", Secret);
            if (Subject is not null) { writer.WriteString("subject", Subject); }
            if (SecretExpiresAt is { } expires) { writer.WriteString("secretExpiresAt", expires); }
            if (RefreshSecret is not null)
            {
                writer.WriteString("refreshSecret", RefreshSecret);
                writer.WriteString("refreshExpiresAt", RefreshExpiresAt!.Value);
            }
            writer.WriteEndObject();
        }
        try
        {
            if (buffer.WrittenCount > MaximumBlobBytes)
            { throw new InvalidDataException("The provider sign-in exceeds the Windows credential bound."); }
            return buffer.WrittenSpan.ToArray();
        }
        finally { buffer.Clear(); }
    }

    /// <summary>Rejects every malformed, unknown, duplicate or out-of-bound saved value rather than defaulting it.</summary>
    internal static ProviderCredentialRecord Parse(ReadOnlyMemory<byte> blob)
    {
        if (blob.Length is 0 or > MaximumBlobBytes) { throw Malformed(); }
        try
        {
            using var document = JsonDocument.Parse(blob, Strict);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { throw Malformed(); }
            int? version = null;
            string? secret = null, subject = null, refresh = null;
            DateTimeOffset? secretExpires = null, refreshExpires = null;
            foreach (var property in root.EnumerateObject())
            {
                switch (property.Name)
                {
                    case "version": version = property.Value.GetInt32(); break;
                    case "secret": secret = Text(property.Value); break;
                    case "subject": subject = Text(property.Value); break;
                    case "secretExpiresAt": secretExpires = Instant(property.Value); break;
                    case "refreshSecret": refresh = Text(property.Value); break;
                    case "refreshExpiresAt": refreshExpires = Instant(property.Value); break;
                    default: throw Malformed();
                }
            }
            if (version != Version || secret is null) { throw Malformed(); }
            return new(secret, subject, secretExpires, refresh, refreshExpires);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException or InvalidDataException)
        { throw Malformed(); }
    }

    private static string Text(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Malformed();

    private static DateTimeOffset Instant(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && value.TryGetDateTimeOffset(out var instant) ? instant : throw Malformed();

    private static void RequireSecret(string? secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length > MaximumSecretLength || secret.Any(character => character is < '!' or > '~'))
        { throw new InvalidDataException("A provider secret must be bounded printable ASCII without whitespace."); }
    }

    private static InvalidDataException Malformed() => new("The saved provider sign-in is malformed.");
}
