using System.Security.Principal;
using Kora.Core.Dependencies;
using Kora.Core.Voice;
using Kora.Windows.Audio;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging;

namespace Kora.Setup;

internal sealed class OptionalComponentSetup(ILogger<KokoroTextToSpeechProvider> logger,
    ICopilotCliSetup copilot, Func<bool>? isElevated = null) : IOptionalComponentSetup
{
    public async Task PrepareAsync(OptionalComponents components, IProgress<string> progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(components);
        ArgumentNullException.ThrowIfNull(progress);
        // Burn's engine elevates separately. Per-user assets must belong to the interactive BA user.
        if ((isElevated ?? IsElevated)())
        {
            throw new InvalidOperationException(
                "Optional components require non-elevated setup. Close setup and run it normally, not as administrator.");
        }

        if (components.PowerShell)
        {
            progress.Report("Installing or reusing PowerShell 7 for this user (Microsoft; MIT).");
            await new WindowsPowerShellSetupService().InstallAsync(cancellationToken);
            progress.Report("PowerShell 7 verified.");
        }

        if (components.Copilot)
        {
            progress.Report("Installing, updating or reusing the GitHub Copilot CLI for this user.");
            await copilot.InstallAsync(cancellationToken);
            progress.Report("GitHub Copilot CLI verified. Sign in later in Kora; no account access or requests were started.");
        }

        if (components.LocalInference)
        {
            progress.Report("Preparing Ollama and the pinned qwen3:1.7b model for this user.");
            using var httpClient = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
            }) { Timeout = TimeSpan.FromMinutes(30) };
            using var ollama = new WindowsOllamaSetupService(httpClient);
            await ollama.InstallAsync(new Progress<LocalModelSetupProgress>(update => progress.Report(update.Detail)),
                cancellationToken);
        }

        if (components.Kokoro)
        {
            progress.Report("Downloading and verifying Kokoro neural voice assets for this user (about 229 MB).");
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            using var kokoro = new KokoroTextToSpeechProvider(new ApplicationDataPaths(developmentBuild: false),
                client, logger);
            await kokoro.InstallAsync(new Progress<SpeechProviderInstallProgress>(update =>
                progress.Report($"Kokoro: {update.Stage}, {update.Percentage}%.")), cancellationToken);
            if (!kokoro.IsInstalled || kokoro.GetVoices().Count == 0)
            {
                throw new InvalidOperationException("Kokoro setup did not produce verified model and voice assets.");
            }

            progress.Report("Kokoro model loaded and voices verified. No speech playback or microphone capture started.");
        }
        foreach (var choice in components.Speech)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await choice.PrepareAsync(progress, cancellationToken);
            progress.Report("Exact speech input data verified. Runtime selection, microphone consent and personal profiles are unchanged.");
        }
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }
}
