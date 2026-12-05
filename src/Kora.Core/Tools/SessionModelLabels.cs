namespace Kora.Core.Tools;

/// <summary>Display labels of an effective tuple; inert text, never IDs.</summary>
public sealed record SessionModelLabels(string Model, string Reasoning, string Context);
