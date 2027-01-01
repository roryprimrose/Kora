using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;

using Microsoft.Extensions.Logging;

namespace Kora.Windows.Dependencies;

/// <summary>Read-only observation of the installed per-user runtime. No model execution, process start, install or alternate endpoint.</summary>
public sealed partial class WindowsOllamaRuntimeObservation(ILogger<WindowsOllamaRuntimeObservation> logger)
    : IWindowsOllamaRuntimeObservation
{
    public ProviderAccountId ObserveAccount()
    {
        using var identity = WindowsIdentity.GetCurrent(TokenAccessLevels.Query);
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Current Windows account is unknown; on-device models are unavailable.");
        return new("windows." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid))));
    }

    public Task<WindowsOllamaRuntimeIdentity?> FindAsync(CancellationToken cancellationToken) =>
        ObserveProcessAsync(null, cancellationToken);

    public async Task<bool> IsCurrentAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        return await ObserveProcessAsync(runtime, cancellationToken).ConfigureAwait(false) is not null;
    }

    private async Task<WindowsOllamaRuntimeIdentity?> ObserveProcessAsync(WindowsOllamaRuntimeIdentity? expected,
        CancellationToken cancellationToken)
    {
        var result = await WindowsOllamaToolProcessObservation.ObserveAsync(expected, cancellationToken).ConfigureAwait(false);
        if (result.Identity is null) { ProcessVerificationFailed(logger, result.Stage, result.NativeError); }
        return result.Identity;
    }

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

    private async Task<byte[]> SendAsync(HttpClient client, WindowsOllamaRuntimeIdentity runtime, string path,
        CancellationToken token)
    {
        if (!await IsCurrentAsync(runtime, token).ConfigureAwait(false))
        { throw new InvalidDataException("The local runtime changed before its metadata was read."); }
        using var timing = ModelDispatchTiming.Begin(ModelDispatchStage.OllamaMetadataRead, token);
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(WindowsOllamaToolTransport.Endpoint, path));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (WindowsOllamaToolTransport.Status(response, request) != ModelTurnOutcome.Succeeded)
        { throw new InvalidDataException("Local metadata was refused or redirected; no other runtime is used."); }
        var bytes = await WindowsOllamaToolTransport.ReadBoundedAsync(response.Content,
            ModelToolProtocol.MaximumOutputUtf8Bytes, token).ConfigureAwait(false);
        timing?.Complete();
        return bytes;
    }
}
