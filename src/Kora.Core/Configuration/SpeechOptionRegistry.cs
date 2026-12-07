namespace Kora.Core.Configuration;

public static class SpeechOptionRegistry
{
    public const int SchemaVersion = 2;
    public static IReadOnlyList<SpeechOptionDescriptor> Options { get; } = Array.AsReadOnly(
    [
        new SpeechOptionDescriptor(SpeechOption.Provider, "settings.speech-audio.setup.provider", "speech provider",
            Kora.Core.Voice.SpeechProviderIds.Windows, "Restores Windows and its advertised default voice."),
        new SpeechOptionDescriptor(SpeechOption.Voice, "settings.speech-audio.output.voice", "speech voice",
            "default", "Restores the selected provider's advertised default voice."),
        new SpeechOptionDescriptor(SpeechOption.SummarySentences, "settings.speech-audio.output.summary-sentences", "speech summary sentences",
            "3", "Restores the default 3-sentence cap; preserves the word cap."),
        new SpeechOptionDescriptor(SpeechOption.SummaryWords, "settings.speech-audio.output.summary-words", "speech summary words",
            "80", "Restores the default 80-word cap; preserves the sentence cap."),
    ]);

    public static SpeechOptionDescriptor Get(SpeechOption option) =>
        Options.Single(item => item.Option == option);
}
