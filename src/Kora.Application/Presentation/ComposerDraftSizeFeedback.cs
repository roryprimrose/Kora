using System.Globalization;

using Kora.Core.Conversation;

namespace Kora.Application.Presentation;

/// <summary>Passive, content-free draft feedback shared by native composer surfaces.</summary>
public static class ComposerDraftSizeFeedback
{
    public static string Format(ConversationTextMeasurement? measurement)
    {
        if (measurement is null) { return "Current draft metrics unavailable: private presentation is closed."; }
        var counts = measurement.IsWellFormed
            ? string.Create(CultureInfo.InvariantCulture, $"{measurement.Utf8Bytes} UTF-8 bytes; {measurement.UnicodeScalars} Unicode scalars (no scalar limit)")
            : "UTF-8 bytes and Unicode scalar count unavailable";
        var feedback = !measurement.IsWellFormed ? "Malformed Unicode. Replace the invalid text."
            : !measurement.IsWithinLimits ? "Draft over limit. Shorten the text."
            : measurement.HasUnsupportedContent ? "Remove unsupported control or binary content."
            : !measurement.IsSubmissionShapeValid ? "Enter a message that isn't blank."
            : "Size and format are valid.";
        return string.Create(CultureInfo.InvariantCulture,
            $"{feedback} Draft: {counts}; {measurement.Utf16CodeUnits} UTF-16 code units. Limits: {ConversationText.MaximumUtf8Bytes} UTF-8 bytes / {ConversationText.MaximumUtf16Characters} UTF-16 code units. Conversation, permission and credential checks are separate.");
    }
}
