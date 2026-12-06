namespace Kora.Windows.Dependencies;

/// <summary>What the running runtime reports about itself and its installed models.</summary>
public sealed record WindowsOllamaRuntimeMetadata(string Version, IReadOnlyList<WindowsOllamaInstalledModel> Models);
