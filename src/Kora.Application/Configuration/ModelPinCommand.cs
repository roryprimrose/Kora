namespace Kora.Application.Configuration;

/// <summary>
/// "Pin {model}" and "Unpin {model}": change the device-local pinned list. Names are spoken text resolved later against
/// current catalogues; pins are acknowledged without confirmation because they change only presentation order.
/// </summary>
public sealed record ModelPinCommand(bool Pin, string Name)
{
    public static ModelPinCommand? Parse(string input, string assistantName)
    {
        if (ModelPhraseText.Normalize(input, assistantName) is not { } text) { return null; }
        // Normalization trims and collapses spaces, so a matched prefix is always followed by a name.
        if (text.StartsWith("pin ", StringComparison.Ordinal)) { return new(true, text["pin ".Length..]); }
        return text.StartsWith("unpin ", StringComparison.Ordinal) ? new(false, text["unpin ".Length..]) : null;
    }
}
