namespace Kora.Windows.Dependencies;

/// <summary>A provider's current sign-in state and a short user-facing explanation.</summary>
public sealed record ProviderSignInStatus(ProviderSignInState State, string Message);
