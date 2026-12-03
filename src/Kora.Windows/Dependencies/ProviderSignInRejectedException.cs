namespace Kora.Windows.Dependencies;

/// <summary>The provider answered that the entered credential is invalid or revoked; nothing was saved.</summary>
public sealed class ProviderSignInRejectedException : Exception
{
    public ProviderSignInRejectedException() : this("The provider rejected the credential.") { }

    public ProviderSignInRejectedException(string message) : base(message) { }

    public ProviderSignInRejectedException(string message, Exception innerException) : base(message, innerException) { }
}
