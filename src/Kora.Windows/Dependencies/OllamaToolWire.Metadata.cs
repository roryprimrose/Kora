using System.Text;
using System.Text.Json;
using Kora.Core.Dependencies;

namespace Kora.Windows.Dependencies;

internal static partial class OllamaToolWire
{
    // This walker preserves the native envelope's fields until validation. Canonical admission is still Core-owned.
    private static JsonDocument ReadJson(byte[] bytes) => ReadJson(bytes, ModelToolProtocol.MaximumOutputUtf8Bytes);

    internal static JsonDocument ReadJson(byte[] bytes, int maximumBytes)
    {
        if (bytes.Length == 0 || bytes.Length > maximumBytes)
        { throw new InvalidDataException("The native JSON envelope exceeds the complete output bound."); }
        try
        {
            var text = StrictUtf8.GetString(bytes);
            var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 16 });
            try { ValidateNativeJson(document.RootElement); }
            catch { document.Dispose(); throw; }
            return document;
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException or InvalidOperationException)
        { throw new InvalidDataException("The complete native response is malformed.", exception); }
    }

    private static void ValidateNativeJson(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in element.EnumerateObject())
            {
                ValidateNativeText(field.Name);
                if (!names.Add(field.Name)) { throw new InvalidDataException("Duplicate native fields are not admitted."); }
                ValidateNativeJson(field.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var value in element.EnumerateArray()) { ValidateNativeJson(value); }
        }
        else if (element.ValueKind == JsonValueKind.String) { ValidateNativeText(element.GetString()!); }
    }

    private static void ValidateNativeText(string value)
    {
        try { StrictUtf8.GetByteCount(value); }
        catch (EncoderFallbackException exception) { throw new InvalidDataException("Malformed native Unicode.", exception); }
        if (value.Any(character => char.IsControl(character) && character is not ('\r' or '\n' or '\t')))
        { throw new InvalidDataException("Native control characters are not admitted."); }
    }

    internal static void VerifyVersion(byte[] bytes, string version)
    {
        if (!string.Equals(ReadVersion(bytes), version, StringComparison.Ordinal))
        { throw new InvalidDataException("The observed runtime differs from the exact host-owned profile."); }
    }

    internal static string ReadVersion(byte[] bytes)
    {
        using var document = ReadJson(bytes);
        RequireFields(document.RootElement, ["version"]);
        var version = Text(document.RootElement, "version");
        if (string.IsNullOrWhiteSpace(version) || version.Length > 64)
        { throw new InvalidDataException("Invalid native runtime version."); }
        return version;
    }

    /// <summary>Reads the installed model names and digests. Entries Kora can't name exactly are left out.</summary>
    internal static IReadOnlyList<WindowsOllamaInstalledModel> ReadModels(byte[] bytes)
    {
        using var document = ReadJson(bytes);
        RequireFields(document.RootElement, ["models"]);
        var models = document.RootElement.GetProperty("models");
        if (models.ValueKind != JsonValueKind.Array) { throw new InvalidDataException("Invalid native model catalogue."); }
        var result = new List<WindowsOllamaInstalledModel>();
        foreach (var item in models.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !item.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || !item.TryGetProperty("digest", out var digest) || digest.ValueKind != JsonValueKind.String)
            { throw new InvalidDataException("Invalid native model entry."); }
            var observed = digest.GetString()!;
            if (observed.StartsWith("sha256:", StringComparison.Ordinal)) { observed = observed[7..]; }
            if (!WindowsOllamaInstalledModel.IsValidName(name.GetString()) || !WindowsOllamaToolEndpointBinding.IsDigest(observed))
            { continue; }
            if (result.Any(model => string.Equals(model.Name, name.GetString(), StringComparison.Ordinal)))
            { throw new InvalidDataException("Ambiguous native model catalogue."); }
            result.Add(new(name.GetString()!, observed));
        }
        return result.AsReadOnly();
    }

    /// <summary>Only the exact digest-matched entry can supply vision and a context ceiling.</summary>
    internal static (bool Vision, int? ContextLength) VerifyModel(byte[] bytes, string model, string digest)
    {
        using var document = ReadJson(bytes);
        RequireFields(document.RootElement, ["models"]);
        var models = document.RootElement.GetProperty("models");
        if (models.ValueKind != JsonValueKind.Array) { throw new InvalidDataException("Invalid native model catalogue."); }
        var names = new HashSet<string>(StringComparer.Ordinal);
        var found = false;
        var vision = false;
        int? contextLength = null;
        foreach (var item in models.EnumerateArray())
        {
            RequireFields(item, ["name", "digest"], ["model", "modified_at", "size", "details", "capabilities"]);
            var name = Text(item, "name");
            if (!names.Add(name)) { throw new InvalidDataException("Ambiguous native model catalogue."); }
            if (item.TryGetProperty("model", out _) && !string.Equals(Text(item, "model"), name, StringComparison.Ordinal))
            { throw new InvalidDataException("Native model aliases disagree."); }
            if (item.TryGetProperty("size", out var size)
                && (size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out var length) || length < 0))
            { throw new InvalidDataException("Invalid native model size."); }
            if (item.TryGetProperty("modified_at", out _)) { _ = Text(item, "modified_at"); }
            if (item.TryGetProperty("details", out var details))
            {
                RequireFields(details, ["parent_model", "format", "family", "families", "parameter_size", "quantization_level"],
                    ["context_length", "embedding_length", "runner"]);
                foreach (var field in details.EnumerateObject())
                {
                    if (string.Equals(field.Name, "families", StringComparison.Ordinal))
                    {
                        if (field.Value.ValueKind != JsonValueKind.Array
                            || field.Value.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String))
                        { throw new InvalidDataException("Invalid native model families."); }
                    }
                    else if (field.Name is "context_length" or "embedding_length")
                    {
                        if (field.Value.ValueKind != JsonValueKind.Number
                            || !field.Value.TryGetInt32(out var count) || count <= 0)
                        { throw new InvalidDataException("Invalid native model dimensions."); }
                    }
                    else
                    {
                        var text = Text(details, field.Name);
                        if (string.Equals(field.Name, "runner", StringComparison.Ordinal) && string.IsNullOrWhiteSpace(text))
                        { throw new InvalidDataException("Invalid native model runner observation."); }
                    }
                }
            }
            var observedCapabilities = new HashSet<string>(StringComparer.Ordinal);
            if (item.TryGetProperty("capabilities", out var capabilities))
            {
                if (capabilities.ValueKind != JsonValueKind.Array)
                { throw new InvalidDataException("Invalid native model capability observations."); }
                foreach (var capability in capabilities.EnumerateArray())
                {
                    if (capability.ValueKind != JsonValueKind.String
                        || string.IsNullOrWhiteSpace(capability.GetString())
                        || !observedCapabilities.Add(capability.GetString()!))
                    { throw new InvalidDataException("Invalid or duplicate native model capability observations."); }
                }
            }
            var observed = Text(item, "digest");
            if (observed.StartsWith("sha256:", StringComparison.Ordinal)) { observed = observed[7..]; }
            if (!WindowsOllamaToolEndpointBinding.IsDigest(observed))
            { throw new InvalidDataException("Invalid native model digest."); }
            if (string.Equals(name, model, StringComparison.Ordinal))
            {
                if (!string.Equals(observed, digest, StringComparison.OrdinalIgnoreCase))
                { throw new InvalidDataException("The observed model differs from the exact host-owned digest."); }
                found = true;
                vision = observedCapabilities.Contains("vision");
                if (details.ValueKind == JsonValueKind.Object && details.TryGetProperty("context_length", out var limit))
                { contextLength = limit.GetInt32(); }
            }
        }
        if (!found) { throw new InvalidDataException("The exact host-selected model is unavailable."); }
        return (vision, contextLength);
    }
}
