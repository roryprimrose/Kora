using System.Text.Json;

namespace Kora.Core.Scripts;

/// <summary>
/// A script the model wrote and its one-sentence purpose. Both are untrusted model text: the user reviews the whole
/// script and the purpose is shown as the model's own words, never as Kora's description or approval.
/// </summary>
public sealed record ConversationScriptRequest
{
    public const int MaximumPurposeLength = 200;

    private ConversationScriptRequest(string script, string purpose)
    {
        Script = script;
        Purpose = purpose;
    }

    public string Script { get; }
    public string Purpose { get; }

    public static ConversationScriptRequest Read(JsonElement input)
    {
        var fields = input.EnumerateObject().ToArray();
        if (fields.Length != 2 || fields.Any(field => field.Name is not ("script" or "purpose")
                || field.Value.ValueKind != JsonValueKind.String)
            || !input.TryGetProperty("script", out var script) || !input.TryGetProperty("purpose", out var purpose))
        { throw new InvalidDataException("A script needs exactly its complete text and a one-sentence purpose."); }
        var text = script.GetString()!;
        var reason = purpose.GetString()!.Trim();
        if (string.IsNullOrWhiteSpace(text) || reason.Length is 0 or > MaximumPurposeLength || reason.Any(char.IsControl))
        { throw new InvalidDataException("The script is empty or its purpose isn't one short sentence."); }
        return new(text, reason);
    }

    // Script text is user-visible content; keep it out of anything that formats this record.
    public override string ToString() => nameof(ConversationScriptRequest);
}
