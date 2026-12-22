namespace Kora.Application.Presentation;

/// <summary>Cached picker presentation only. An unknown account is not evidence of a missing sign-in.</summary>
internal enum HostedModelAccount
{
    Unknown,
    SignedOut,
    SignInAgain,
    SigningIn,
    SignedIn,
    Unavailable,
    CliRequired,
    OnlineDisabled,
    SettingsUnknown,
}
