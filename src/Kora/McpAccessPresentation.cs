using Kora.Core.Mcp;

namespace Kora;

internal static class McpAccessPresentation
{
    internal static string ActionLabel(McpAccessAction action) => action switch
    {
        McpAccessAction.Check => "Check access",
        McpAccessAction.SignIn => "Sign in",
        McpAccessAction.SignOut => "Sign out",
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    internal static string StatusText(McpAccessStatus status, bool effective) => status switch
    {
        McpAccessStatus.Unknown => effective
            ? "Access hasn't been checked for the current configuration. Choose Check access, then Sign in if required."
            : "Turn on this server and refresh the list before checking access.",
        McpAccessStatus.Public => "This server did not ask for sign-in during the access check.",
        McpAccessStatus.SignInRequired => effective
            ? "This server requires sign-in. Choose Sign in."
            : "This server requires sign-in. Turn on the server and refresh the list before signing in.",
        McpAccessStatus.SignedIn => "Kora has a saved sign-in. Sign out removes it from this device, not from your browser.",
        McpAccessStatus.SignInExpired => "Kora can't use this saved sign-in. Choose Sign out to remove it, then sign in again.",
        McpAccessStatus.Unsupported => effective
            ? "Kora can't use this server's access setup. After correcting the server configuration, refresh the list and choose Check access."
            : "Kora can't use this server's access setup. Check the configuration before turning this server on.",
        McpAccessStatus.Unavailable => "Kora couldn't verify the saved sign-in. Choose Sign out to remove it from this device, then refresh the list.",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };
}
