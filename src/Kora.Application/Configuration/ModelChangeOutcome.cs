namespace Kora.Application.Configuration;

/// <summary>A short visual/spoken result. Pending means a readback is waiting for "confirm model change".</summary>
public sealed record ModelChangeOutcome(string Title, string Text, bool Pending = false);
