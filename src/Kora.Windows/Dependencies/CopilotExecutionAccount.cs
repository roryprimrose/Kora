using Kora.Core.Providers;

namespace Kora.Windows.Dependencies;

/// <summary>One signed-in account bound to the verified runtime for one exact profile; never ambient sign-in.</summary>
public sealed class CopilotExecutionAccount
{
    public CopilotExecutionAccount(ProviderProfileTuple profile, string login, string token,
        string executablePath, string workingDirectory, string baseDirectory,
        IReadOnlyDictionary<string, string> environment, DateTimeOffset expiresAt)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentException.ThrowIfNullOrWhiteSpace(login);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (profile.Service != ProviderService.Copilot || !Path.IsPathFullyQualified(executablePath)
            || !Path.IsPathFullyQualified(workingDirectory) || !Path.IsPathFullyQualified(baseDirectory)
            || expiresAt == DateTimeOffset.MaxValue)
        {
            throw new InvalidDataException("Copilot enablement requires an exact profile and host-owned absolute runtime paths.");
        }
        Profile = profile;
        Login = login;
        Token = token;
        ExecutablePath = executablePath;
        WorkingDirectory = workingDirectory;
        BaseDirectory = baseDirectory;
        Environment = CopilotExecutionEnvironment.Copy(environment);
        this.expiresAt = expiresAt;
    }

    public ProviderProfileTuple Profile { get; }
    public string Login { get; }
    private DateTimeOffset expiresAt;
    public DateTimeOffset ExpiresAt { get { lock (gate) { return expiresAt; } } }
    private readonly Lock gate = new();
    /// <summary>Only the owning broker extends this lease, after audited revalidation of the same approval.</summary>
    internal void Renew(DateTimeOffset value) { lock (gate) { expiresAt = value; } }

    internal string Token { get; }
    internal string ExecutablePath { get; }
    internal string WorkingDirectory { get; }
    internal string BaseDirectory { get; }
    internal IReadOnlyDictionary<string, string> Environment { get; }
}
