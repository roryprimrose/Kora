using System.Diagnostics;
using System.Globalization;
using Kora.Core.Dependencies;
using Kora.Windows.Skills.RuntimeSetup;
using Kora.Windows.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Win32.SafeHandles;

namespace Kora.Windows.Dependencies;

/// <summary>
/// Discovers the installed GitHub Copilot runtime at fixed winget locations, verifies it is signed by GitHub, Inc. and
/// is a 1.x release no older than the pinned SDK's runtime, and holds it read-only for use. There is no PATH search,
/// environment override, user-entered path or download; anything else fails closed with install or update guidance.
/// </summary>
public sealed partial class CopilotRuntimeLocator : ICopilotDeploymentApprovalSource, IDisposable
{
    /// <summary>Kora uses the pinned Microsoft.Copilot.SDK package's CopilotCliVersion as its 1.x floor, separate from protocol negotiation.</summary>
    internal static readonly Version MinimumVersion = new(1, 0, 129);
    private static readonly TimeSpan ApprovalLifetime = TimeSpan.FromDays(1);
    private readonly IApplicationDataPaths paths;
    private readonly TimeProvider time;
    private readonly ILogger<CopilotRuntimeLocator> logger;
    private readonly Func<IReadOnlyList<string>> candidates;
    private readonly Action<string> verifySignature;
    private readonly Func<string, string?> readVersion;
    private readonly Func<SafeFileHandle, string> readIdentity;
    private readonly Lock gate = new();
    private FileStream? held;
    private CopilotDeploymentApproval? approval;
    private bool disposed;

    public CopilotRuntimeLocator(IApplicationDataPaths paths, TimeProvider time, ILogger<CopilotRuntimeLocator> logger)
        : this(paths, time, logger, InstalledCandidates,
            path => WindowsBundledRuntimeSignature.VerifyPublisher(path, "GitHub, Inc."),
            path => FileVersionInfo.GetVersionInfo(path).ProductVersion) { }

    internal CopilotRuntimeLocator(IApplicationDataPaths paths, TimeProvider time, ILogger<CopilotRuntimeLocator> logger,
        Func<IReadOnlyList<string>> candidates, Action<string> verifySignature, Func<string, string?> readVersion,
        Func<SafeFileHandle, string>? readIdentity = null)
    {
        this.paths = paths; this.time = time; this.logger = logger;
        this.candidates = candidates; this.verifySignature = verifySignature; this.readVersion = readVersion;
        this.readIdentity = readIdentity ?? WindowsFileIdentity.Read;
    }

    internal static IReadOnlyList<string> InstalledCandidates()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return
        [
            Path.Combine(local, "GitHubCopilotCLI", "copilot.exe"),
            Path.Combine(local, "Microsoft", "WinGet", "Packages", "GitHub.Copilot_Microsoft.Winget.Source_8wekyb3d8bbwe", "copilot.exe"),
        ];
    }

    /// <summary>Inspects the runtime without executing it, creating storage or retaining an approval.</summary>
    public CopilotRuntimeStatus Inspect() => ObserveCore(prepare: false);

    /// <summary>Discovers and verifies the runtime without executing it.</summary>
    public CopilotRuntimeStatus Observe() => ObserveCore(prepare: true);

    private CopilotRuntimeStatus ObserveCore(bool prepare)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (approval is not null && StillHeld()) { return Ready(approval.ExecutablePath); }
            return Discover(prepare);
        }
    }

    public ValueTask<CopilotDeploymentApproval?> ResolveAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (disposed) { return ValueTask.FromResult<CopilotDeploymentApproval?>(null); }
            // The held file does not pin its ancestors. Validate the path at resolution, then check expiry after I/O.
            if (approval is null || approval.ExpiresAt <= time.GetUtcNow() || !StillHeld() || approval.ExpiresAt <= time.GetUtcNow())
            { Discover(prepare: true); }
            return ValueTask.FromResult(approval);
        }
    }

    private CopilotRuntimeStatus Discover(bool prepare)
    {
        ReleaseCore();
        CopilotRuntimeStatus? first = null;
        foreach (var path in candidates())
        {
            var outcome = TryAdmit(path, prepare);
            if (outcome.State == CopilotRuntimeState.Ready) { return outcome; }
            if (outcome.State != CopilotRuntimeState.NotInstalled) { first ??= outcome; }
        }
        return first ?? new(CopilotRuntimeState.NotInstalled,
            "The GitHub Copilot CLI isn't installed. Kora runs Copilot through it. Choose Install GitHub Copilot CLI in Settings, Models or Readiness.");
    }

    private CopilotRuntimeStatus TryAdmit(string path, bool prepare)
    {
        if (!Path.IsPathFullyQualified(path) || !File.Exists(path))
        { return new(CopilotRuntimeState.NotInstalled, "GitHub Copilot isn't installed."); }
        FileStream? opened = null;
        try
        {
            if (new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed)
            { return Untrusted(path); }
            RestrictedStorageDirectory.RejectReparseAncestors(path);
            opened = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try { verifySignature(path); }
            catch (Exception exception) when (exception is InvalidDataException or IOException)
            {
                RuntimeRejected(logger, exception.GetType().Name);
                return Untrusted(path);
            }
            var version = ParseVersion(readVersion(path));
            var required = MinimumVersion.ToString(3) + " or later in " + MinimumVersion.Major.ToString(CultureInfo.InvariantCulture) + ".x";
            if (version is not null && version.Major == MinimumVersion.Major && version < MinimumVersion)
            {
                return new(CopilotRuntimeState.Unsupported, "GitHub Copilot CLI " + version + " is too old; Kora needs " + required
                    + ". In Settings > Models, choose Update GitHub Copilot CLI.", path);
            }
            if (version is null || version.Major != MinimumVersion.Major)
            {
                return new(CopilotRuntimeState.Unsupported, "GitHub Copilot CLI " + (version?.ToString() ?? "of an unknown version")
                    + " isn't supported; Kora needs " + required + ". Reinstall it with \"winget install GitHub.Copilot\".");
            }
            if (!prepare) { return Ready(path); }
            var storage = new RestrictedStorageDirectory(paths, includeKeys: false,
                partitionName: "CopilotRuntime-" + Guid.NewGuid().ToString("N"));
            storage.CreateNew();
            var system = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var environment = new Dictionary<string, string>(StringComparer.Ordinal)
            { ["SystemRoot"] = system, ["WINDIR"] = system, ["TEMP"] = storage.Artifacts, ["TMP"] = storage.Artifacts };
            approval = new(path, storage.Artifacts, storage.Root, environment, time.GetUtcNow().Add(ApprovalLifetime));
            held = opened;
            opened = null;
            return Ready(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            RuntimeRejected(logger, exception.GetType().Name);
            return Untrusted(path);
        }
        finally { opened?.Dispose(); }
    }

    private bool StillHeld()
    {
        try
        {
            RestrictedStorageDirectory.RejectReparseAncestors(approval!.ExecutablePath);
            using var current = File.OpenHandle(approval.ExecutablePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return held is not null && string.Equals(readIdentity(current), readIdentity(held.SafeFileHandle), StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            RuntimeRejected(logger, exception.GetType().Name);
            return false;
        }
    }

    internal static Version? ParseVersion(string? product)
    {
        if (string.IsNullOrWhiteSpace(product)) { return null; }
        var core = product.Split('-', '+', ' ')[0];
        return Version.TryParse(core, out var version) && version.Build >= 0 ? new(version.Major, version.Minor, version.Build) : null;
    }

    private static CopilotRuntimeStatus Ready(string path) =>
        new(CopilotRuntimeState.Ready, "GitHub Copilot CLI found at " + path + " and verified as signed by GitHub, Inc.");

    private static CopilotRuntimeStatus Untrusted(string path) =>
        new(CopilotRuntimeState.Untrusted, "The GitHub Copilot CLI at " + path
            + " isn't verified as signed by GitHub, Inc., so Kora won't run it. Reinstall it with \"winget install GitHub.Copilot\".");

    private void ReleaseCore()
    {
        approval = null;
        held?.Dispose();
        held = null;
    }

    public void Dispose()
    {
        lock (gate) { disposed = true; ReleaseCore(); }
    }
}
