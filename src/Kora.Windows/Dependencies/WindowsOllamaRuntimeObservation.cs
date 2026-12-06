using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Windows.Storage;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

/// <summary>Read-only observation of the installed per-user runtime. No model execution, process start, install or alternate endpoint.</summary>
public sealed partial class WindowsOllamaRuntimeObservation(ILogger<WindowsOllamaRuntimeObservation> logger)
    : IWindowsOllamaRuntimeObservation
{
    private const long MaximumExecutableBytes = 268435456;

    public ProviderAccountId ObserveAccount()
    {
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Current Windows account is unknown; on-device models are unavailable.");
        return new("windows." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid))));
    }

    public async Task<WindowsOllamaRuntimeIdentity?> FindAsync(CancellationToken cancellationToken)
    {
        string digest;
        try
        {
            var path = WindowsOllamaSetupService.InstalledExecutablePath;
            RestrictedStorageDirectory.RejectReparseAncestors(path);
            await using var executable = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                4096, FileOptions.Asynchronous);
            if (executable.Length is <= 0 or > MaximumExecutableBytes)
            { throw new InvalidDataException("The installed runtime executable exceeds its size bound."); }
            digest = Convert.ToHexString(await SHA256.HashDataAsync(executable, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ObservationUnavailable(logger, "executable-unavailable");
            return null;
        }
        var processes = Process.GetProcessesByName("ollama");
        try
        {
            WindowsOllamaRuntimeIdentity? selected = null;
            foreach (var process in processes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (process.HasExited || !string.Equals(process.MainModule?.FileName,
                        WindowsOllamaSetupService.InstalledExecutablePath, StringComparison.OrdinalIgnoreCase))
                    { continue; }
                    var runtime = new WindowsOllamaRuntimeIdentity(process.Id, new DateTimeOffset(process.StartTime.ToUniversalTime()),
                        WindowsOllamaSetupService.InstalledExecutablePath, digest);
                    if (!await WindowsOllamaToolProcessObservation.IsCurrentAsync(runtime, cancellationToken).ConfigureAwait(false))
                    { continue; }
                    if (selected is not null)
                    {
                        ObservationUnavailable(logger, "ambiguous-process");
                        return null;
                    }
                    selected = runtime;
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                { ObservationUnavailable(logger, "process-inaccessible"); }
            }
            if (selected is null) { ObservationUnavailable(logger, "runtime-not-running"); }
            return selected;
        }
        finally { foreach (var process in processes) { process.Dispose(); } }
    }

    public Task<bool> IsCurrentAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken) =>
        WindowsOllamaToolProcessObservation.IsCurrentAsync(runtime, cancellationToken);

    public async Task<WindowsOllamaRuntimeMetadata?> ReadAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken)
    {
        try
        {
            using var client = WindowsOllamaToolTransport.CreateClient();
            var version = OllamaToolWire.ReadVersion(await SendAsync(client, runtime, "api/version", cancellationToken).ConfigureAwait(false));
            var models = OllamaToolWire.ReadModels(await SendAsync(client, runtime, "api/tags", cancellationToken).ConfigureAwait(false));
            cancellationToken.ThrowIfCancellationRequested();
            return await IsCurrentAsync(runtime, cancellationToken).ConfigureAwait(false) ? new(version, models) : null;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException)
        {
            ObservationUnavailable(logger, "runtime-metadata-unavailable");
            return null;
        }
    }

    private static async Task<byte[]> SendAsync(HttpClient client, WindowsOllamaRuntimeIdentity runtime, string path,
        CancellationToken token)
    {
        if (!await WindowsOllamaToolProcessObservation.IsCurrentAsync(runtime, token).ConfigureAwait(false))
        { throw new InvalidDataException("The local runtime changed before its metadata was read."); }
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(WindowsOllamaToolTransport.Endpoint, path));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (WindowsOllamaToolTransport.Status(response, request) != ModelTurnOutcome.Succeeded)
        { throw new InvalidDataException("Local metadata was refused or redirected; no other runtime is used."); }
        return await WindowsOllamaToolTransport.ReadBoundedAsync(response.Content,
            ModelToolProtocol.MaximumOutputUtf8Bytes, token).ConfigureAwait(false);
    }
}
