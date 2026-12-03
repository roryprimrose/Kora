namespace Kora.Windows.Dependencies;

/// <summary>Content-free sign-in state for presentation; never a credential or use authority.</summary>
public enum ProviderSignInState
{
    SignedOut,
    SignedIn,
    SignInAgain,
    Unavailable,
}
