using System.Reflection;
using Kora.Windows.Dependencies;

namespace Kora;

/// <summary>The build's public GitHub App registration (MSBuild <c>KoraGitHubAppClientId</c>); absent or malformed keeps sign-in unavailable.</summary>
internal static class GitHubAppRegistration
{
    internal static GitHubAppClientId? ClientId { get; } = GitHubAppClientId.TryCreate(typeof(GitHubAppRegistration).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(attribute => string.Equals(attribute.Key, "KoraGitHubAppClientId", StringComparison.Ordinal))?.Value);
}
