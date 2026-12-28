namespace Kora.Windows.Mcp;

/// <summary>
/// Sanitized sign-in failures used where a lower-level exception is translated. The cause is intentionally not
/// retained because transport, DNS, socket and JSON exceptions can carry addresses, payload fragments or credentials.
/// </summary>
internal static class McpOAuthFailure
{
    internal static IOException SignInTimedOut() => new("Sign-in took too long and was stopped. Start sign-in again.");

    internal static IOException RefreshTimedOut() => new("Renewing the sign-in took too long. Try again later or sign in again.");

    internal static IOException ResponseTimedOut() => new("The sign-in service took too long to respond.");

    internal static IOException Unreachable() => new("Kora couldn't reach the sign-in service.");

    internal static InvalidDataException InvalidJson() => new("The sign-in service reply isn't valid JSON.");

    internal static IOException CallbackUnavailable() => new("Kora couldn't get ready to receive the sign-in result.");

    internal static IOException CallbackStopped() => new("Kora stopped receiving the sign-in result.");

    internal static InvalidOperationException BrowserUnavailable() =>
        new("Kora couldn't open your web browser. Check that Windows has a default browser, then start sign-in again.");
}
