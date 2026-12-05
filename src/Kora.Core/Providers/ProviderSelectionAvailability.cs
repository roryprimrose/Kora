namespace Kora.Core.Providers;

/// <summary>Why a saved or effective provider choice does or does not resolve; never execution or egress authority.</summary>
public enum ProviderSelectionAvailability
{
    /// <summary>The exact choice resolves against the current account-bound catalogue.</summary>
    Available,
    /// <summary>No service is selected.</summary>
    ServiceUnset,
    /// <summary>The service has no saved model choice.</summary>
    NoSavedChoice,
    /// <summary>Session choices belong to another service, account or catalogue than the inherited fields.</summary>
    SessionChoiceConflict,
    /// <summary>The on-device runtime installation is missing or unconfirmed.</summary>
    LocalNotInstalled,
    /// <summary>The service has no available catalogue mechanism, runtime or adapter.</summary>
    ServiceUnavailable,
    /// <summary>The service requires native sign-in.</summary>
    SignInRequired,
    /// <summary>The catalogue observation is outside its validity window.</summary>
    CatalogueExpired,
    /// <summary>The choice was saved for a different account.</summary>
    AccountChanged,
    /// <summary>The current catalogue no longer offers the saved model.</summary>
    ModelNotOffered,
    /// <summary>The saved model no longer offers the saved reasoning or context option.</summary>
    OptionNotOffered,
    /// <summary>The saved binding no longer matches the current catalogue revision.</summary>
    CatalogueChanged,
    /// <summary>The saved model's binding changed: its advertised options or admission constraints differ from when it was chosen.</summary>
    ModelChanged,
    /// <summary>The chat is restricted to on-device models, so a hosted service cannot be used in it.</summary>
    OnDeviceOnly,
}
