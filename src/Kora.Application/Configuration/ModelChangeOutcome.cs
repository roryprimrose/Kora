namespace Kora.Application.Configuration;

/// <summary>
/// A short visual/spoken result. Pending means a readback is waiting for "confirm model change", or a numbered model list
/// is waiting for an answer; either must be read back completely when spoken.
/// </summary>
public sealed record ModelChangeOutcome(string Title, string Text, bool Pending = false);
