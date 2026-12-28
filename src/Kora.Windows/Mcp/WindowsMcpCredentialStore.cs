using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kora.Core.Dependencies;
using Kora.Core.Mcp;

namespace Kora.Windows.Mcp;

/// <summary>
/// Keeps one current-user DPAPI-protected credential file per MCP server under the local data root.
/// Callers serialize access; every operation is synchronous, local and bounded.
/// </summary>
internal sealed partial class WindowsMcpCredentialStore(IApplicationDataPaths paths) : IMcpCredentialStore
{
    internal const string FileExtension = ".credential";
    internal const int MaximumServerIdLength = 512;
    internal const int MaximumTokenLength = McpOAuthValidation.MaximumCredentialLength;
    private const int MaximumPlaintextBytes = 64 * 1024;
    private const int MaximumFileBytes = 128 * 1024;
    private const int FormatVersion = 1;
    private static readonly byte[] FileHeader = "KMCPCRD1"u8.ToArray();

    private readonly string directory = Path.Combine(
        (paths ?? throw new ArgumentNullException(nameof(paths))).LocalRoot, "Mcp", "Credentials");

    public bool Exists(string serverId)
    {
        var path = GetPath(serverId);
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.Directory))
            { throw new InvalidDataException("The saved MCP sign-in is not a file."); }
            return true;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    public McpStoredCredential? Read(string serverId)
    {
        var path = GetPath(serverId);
        byte[] contents;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length is < 1 or > MaximumFileBytes)
            { throw new InvalidDataException("The saved MCP sign-in has an invalid size."); }
            contents = new byte[checked((int)stream.Length)];
            stream.ReadExactly(contents);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (EndOfStreamException exception)
        { throw new InvalidDataException("The saved MCP sign-in changed while it was read.", exception); }

        if (!contents.AsSpan().StartsWith(FileHeader))
        { throw new InvalidDataException("The saved MCP sign-in has an unknown format."); }

        var plaintext = Unprotect(contents.AsSpan(FileHeader.Length).ToArray(), serverId);
        try
        {
            var credential = Deserialize(plaintext);
            if (!string.Equals(credential.ServerId, serverId, StringComparison.Ordinal))
            { throw new InvalidDataException("The saved MCP sign-in belongs to a different server."); }
            return credential;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    public void Write(McpStoredCredential credential)
    {
        if (credential is null) { throw new InvalidDataException("An MCP sign-in is required."); }
        Validate(credential);
        var path = GetPath(credential.ServerId);
        var plaintext = Serialize(credential);
        byte[] protectedBytes;
        try
        {
            protectedBytes = Protect(plaintext, credential.ServerId);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        if (FileHeader.Length + protectedBytes.Length > MaximumFileBytes)
        { throw new InvalidDataException("The MCP sign-in is too large to save."); }

        Directory.CreateDirectory(directory);
        var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(FileHeader);
                stream.Write(protectedBytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    public void Delete(string serverId)
    {
        var path = GetPath(serverId);
        try
        {
            File.Delete(path);
            // Interrupted writes can leave protected temporary copies for this server only.
            foreach (var orphan in Directory.EnumerateFiles(directory, $".{Path.GetFileName(path)}.*.tmp"))
            {
                File.Delete(orphan);
            }
        }
        catch (DirectoryNotFoundException) { }
    }

    private string GetPath(string serverId)
    {
        ValidateServerId(serverId);
        return Path.Combine(directory, SlotName(serverId) + FileExtension);
    }

    // The file name is a digest so server identifiers never become path segments or visible metadata.
    private static string SlotName(string serverId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(serverId)));

    private static void Validate(McpStoredCredential credential)
    {
        ValidateServerId(credential.ServerId);
        _ = new McpEndpoint(credential.Destination ?? throw Invalid("The MCP server address is missing."));
        if (credential.AccountId == Guid.Empty || credential.SecretReference == Guid.Empty)
        { throw Invalid("The MCP sign-in account reference is missing."); }

        var tokens = credential.Tokens ?? throw Invalid("The MCP sign-in tokens are missing.");
        if (!McpOAuthValidation.IsBearerCredential(tokens.AccessToken)
            || tokens.RefreshToken is { } refresh && !McpOAuthValidation.IsVisibleAscii(refresh, MaximumTokenLength)
            || !McpOAuthValidation.IsVisibleAscii(tokens.ClientId, McpOAuthValidation.MaximumClientIdLength))
        { throw Invalid("The MCP sign-in details are missing or invalid."); }
        if (tokens.ExpiresAt == default)
        { throw Invalid("The MCP access token has no expiry time."); }

        var issuer = new McpEndpoint(tokens.Issuer ?? throw Invalid("The MCP sign-in issuer is missing.")).Address;
        var tokenEndpoint = new McpEndpoint(tokens.TokenEndpoint
            ?? throw Invalid("The MCP token endpoint is missing.")).Address;
        if (!McpOAuthValidation.SameOrigin(issuer, tokenEndpoint))
        { throw Invalid("The MCP token endpoint must have the same origin as its issuer."); }
    }

    private static void ValidateServerId(string serverId)
    {
        if (string.IsNullOrWhiteSpace(serverId) || serverId.Length > MaximumServerIdLength
            || serverId.Any(char.IsControl))
        { throw Invalid("The MCP server ID is missing or invalid."); }
    }

    private static InvalidDataException Invalid(string message) => new(message);

    private static byte[] Serialize(McpStoredCredential credential)
    {
        var buffer = new ArrayBufferWriter<byte>(8 * 1024);
        try
        {
            using (var writer = new Utf8JsonWriter(buffer))
            {
                var tokens = credential.Tokens;
                writer.WriteStartObject();
                writer.WriteNumber(PropertyNames.Version, FormatVersion);
                writer.WriteString(PropertyNames.ServerId, credential.ServerId);
                writer.WriteString(PropertyNames.Destination, credential.Destination.AbsoluteUri);
                writer.WriteString(PropertyNames.AccountId, credential.AccountId);
                writer.WriteString(PropertyNames.SecretReference, credential.SecretReference);
                writer.WriteString(PropertyNames.AccessToken, tokens.AccessToken);
                if (tokens.RefreshToken is null) { writer.WriteNull(PropertyNames.RefreshToken); }
                else { writer.WriteString(PropertyNames.RefreshToken, tokens.RefreshToken); }
                writer.WriteNumber(PropertyNames.ExpiresAtUtcTicks, tokens.ExpiresAt.UtcTicks);
                writer.WriteString(PropertyNames.ClientId, tokens.ClientId);
                writer.WriteString(PropertyNames.Issuer, tokens.Issuer.AbsoluteUri);
                writer.WriteString(PropertyNames.TokenEndpoint, tokens.TokenEndpoint.AbsoluteUri);
                writer.WriteEndObject();
            }

            if (buffer.WrittenCount > MaximumPlaintextBytes)
            { throw Invalid("The MCP sign-in is too large to save."); }
            return buffer.WrittenSpan.ToArray();
        }
        finally
        {
            buffer.Clear();
        }
    }

    private static McpStoredCredential Deserialize(byte[] plaintext)
    {
        try
        {
            using var document = JsonDocument.Parse(plaintext, new JsonDocumentOptions
            {
                AllowDuplicateProperties = false,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
                MaxDepth = 2,
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != PropertyNames.Count
                || root.GetProperty(PropertyNames.Version).GetInt32() != FormatVersion)
            { throw Invalid("The saved MCP sign-in has an unsupported format."); }

            var refreshElement = root.GetProperty(PropertyNames.RefreshToken);
            var refreshToken = refreshElement.ValueKind == JsonValueKind.Null ? null : RequiredString(refreshElement);
            var expiresAt = new DateTimeOffset(root.GetProperty(PropertyNames.ExpiresAtUtcTicks).GetInt64(), TimeSpan.Zero);
            var credential = new McpStoredCredential(
                RequiredString(root.GetProperty(PropertyNames.ServerId)),
                RequiredUri(root.GetProperty(PropertyNames.Destination)),
                root.GetProperty(PropertyNames.AccountId).GetGuid(),
                root.GetProperty(PropertyNames.SecretReference).GetGuid(),
                new McpOAuthTokens(
                    RequiredString(root.GetProperty(PropertyNames.AccessToken)),
                    refreshToken,
                    expiresAt,
                    RequiredString(root.GetProperty(PropertyNames.ClientId)),
                    RequiredUri(root.GetProperty(PropertyNames.Issuer)),
                    RequiredUri(root.GetProperty(PropertyNames.TokenEndpoint))));
            Validate(credential);
            return credential;
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException
            or InvalidOperationException or FormatException or ArgumentException)
        {
            throw new InvalidDataException("The saved MCP sign-in is damaged.", exception);
        }
    }

    private static string RequiredString(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
            ? element.GetString()!
            : throw Invalid("The saved MCP sign-in has an invalid value.");

    private static Uri RequiredUri(JsonElement element) =>
        Uri.TryCreate(RequiredString(element), UriKind.Absolute, out var address)
            ? address
            : throw Invalid("The saved MCP sign-in has an invalid address.");

    private static class PropertyNames
    {
        internal const string Version = "version";
        internal const string ServerId = "serverId";
        internal const string Destination = "destination";
        internal const string AccountId = "accountId";
        internal const string SecretReference = "secretReference";
        internal const string AccessToken = "accessToken";
        internal const string RefreshToken = "refreshToken";
        internal const string ExpiresAtUtcTicks = "expiresAtUtcTicks";
        internal const string ClientId = "clientId";
        internal const string Issuer = "issuer";
        internal const string TokenEndpoint = "tokenEndpoint";
        internal const int Count = 11;
    }
}
