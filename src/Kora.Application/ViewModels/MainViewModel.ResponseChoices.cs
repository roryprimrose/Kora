using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>Loads response, caption and in-call feedback choices when Settings opens, without showing a result.</summary>
    public AsyncCommand PrepareResponseChoicesCommand { get; private set; } = null!;

    private void InitializeResponseChoices()
    {
        PrepareResponseChoicesCommand = CreateSettingCommand(PrepareResponseChoicesAsync);
        PrepareOutputDeviceChoicesCommand = CreateSettingCommand(PrepareOutputDeviceChoicesAsync);
    }

    // Each choice carries the admission of the user request that loaded it, so the choices are loaded when the user
    // opens the page rather than at startup. Until then the dropdowns would have nothing to show.
    private async Task PrepareResponseChoicesAsync()
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        if (responseModeConfiguration is { } modes && ResponseModeChoices.Count == 0 && CanChangeResponseMode)
        {
            var eligible = CaptureAudioControlEligibility(origin);
            responseModeControlActive = true;
            try { await modes.RefreshAsync(origin, () => !disposed && eligible(), CancellationToken.None); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or OperationCanceledException or TimeoutException)
            {
                modes.HoldUnavailable();
                ApplicationLog.Error(logger, exception, "Loading response mode choices");
            }
            finally
            {
                responseModeControlActive = false;
                SynchronizeResponseModeConfiguration();
            }
        }
        if (speechTextConfiguration is { } captions && SpeechTextChoices.Count == 0 && CanChangeSpeechText)
        {
            var eligible = CaptureAudioControlEligibility(origin);
            speechTextControlActive = true;
            try { await captions.RefreshAsync(origin, eligible, CancellationToken.None); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or OperationCanceledException or TimeoutException)
            {
                captions.HoldUnavailable();
                ApplicationLog.Error(logger, exception, "Loading caption choices");
            }
            finally
            {
                speechTextControlActive = false;
                SynchronizeSpeechTextConfiguration();
            }
        }
        if (inCallFeedbackConfiguration is { } feedback && InCallFeedbackChoices.Count == 0 && CanInspectInCallFeedbackNative)
        {
            var hostEligible = CaptureAudioControlEligibility(origin);
            var nativeLifetime = inCallFeedbackNativeLifetime;
            bool Eligible() => !disposed && hostEligible()
                && ReferenceEquals(nativeLifetime, inCallFeedbackNativeLifetime) && nativeLifetime();
            inCallFeedbackControlActive = true;
            try { await feedback.RefreshAsync(origin, CallPolicyRevision, Eligible, CancellationToken.None); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
                or InvalidOperationException or OperationCanceledException or TimeoutException)
            {
                feedback.HoldUnavailable();
                ApplicationLog.Error(logger, exception, "Loading in-call feedback choices");
            }
            finally
            {
                inCallFeedbackControlActive = false;
                SynchronizeInCallFeedback();
            }
        }
    }
}
