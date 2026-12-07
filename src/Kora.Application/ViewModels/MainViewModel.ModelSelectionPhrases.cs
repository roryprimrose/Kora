using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private (ProviderService Service, HostRevision Revision, long Pins, int Next)? modelListPage;

    internal async Task ExecuteModelSelectionQueryAsync(ModelSelectionCommand command, SecurityAuditInitiator initiator,
        CancellationToken token = default)
    {
        if (disposed) { return; }
        var origin = OriginalOrigin(initiator);
        if (command.Query == ModelSelectionQuery.ChatModel)
        {
            await ShowChatModelAsync(origin, token);
            return;
        }
        if (!CanChangeProviderProfile)
        {
            Transcript = "AI service information needs original input in the current unlocked host and no pending interaction.";
            return;
        }
        var service = providerProfileConfiguration!;
        var remainsEligible = CaptureConfigurationControlEligibility(origin);
        bool Eligible() => !disposed && remainsEligible();
        providerProfileControlActive = true;
        providerFieldPreview = null;
        OnPropertyChanged(nameof(CanChangeProviderProfile));
        try
        {
            var snapshot = await service.RefreshAsync(origin, Eligible, token);
            // Lists are app-wide; the addressed chat only adds whether it can use an online service at all.
            var onDeviceOnlyChat = ChatTarget(origin) is { } chat && sessionProviderConfiguration?.OnDeviceOnly(chat.Entry.Authority.SessionId) == true;
            if (command.Query == ModelSelectionQuery.Services)
            {
                ShowInformation("AI services", ModelSelectionText.Services(snapshot, onDeviceOnlyChat));
                return;
            }
            var provider = command.Service!.Value;
            var name = SettingsText.Service(provider);
            if (command.Query == ModelSelectionQuery.DefaultModel)
            {
                ShowInformation("Default " + name + " model", ModelSelectionText.DefaultModel(snapshot, provider));
                return;
            }
            var revision = snapshot.Observation.For(provider).Revision;
            var pins = pinnedModels?.Current;
            var pinRevision = pinnedModels?.Revision ?? 0;
            var offset = command.Query == ModelSelectionQuery.MoreModels && modelListPage is { } page
                && page.Service == provider && page.Revision == revision && page.Pins == pinRevision ? page.Next : 0;
            var (text, next) = ModelSelectionText.Models(snapshot, provider, offset, pins, onDeviceOnlyChat);
            modelListPage = next is { } following ? (provider, revision, pinRevision, following) : null;
            ShowInformation(name + " models", text);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException or TimeoutException or HttpRequestException)
        {
            ApplicationLog.Error(logger, exception, "Reading AI service and model information");
            if (!disposed) { ShowFailure("AI service information unavailable.", "The cause is unknown. No safe recovery is currently available from this message." + " Nothing was changed."); }
        }
        finally
        {
            providerProfileControlActive = false;
            SynchronizeProviderProfileConfiguration();
            OnPropertyChanged(nameof(CanChangeProviderProfile));
        }
    }

    private async Task ShowChatModelAsync(RequestOrigin origin, CancellationToken token)
    {
        var target = ChatTarget(origin);
        if (target is null)
        {
            ShowInformation("Select a session first.", "Open or select a session, then ask again. No app default was substituted.");
            return;
        }
        if (sessionProviderConfiguration is not { } service)
        {
            ShowFailure("This session's model is unavailable.", "Session model settings aren't available in this host.");
            return;
        }
        var remainsEligible = CaptureConfigurationControlEligibility(origin);
        bool Eligible() => !disposed && remainsEligible() && target.IsResourceCurrent;
        SessionProviderDraft? draft = null;
        try
        {
            // Inspect revalidates the exact chat and input admission as its final step.
            draft = await service.Inspect(target.Entry.Authority.SessionId, origin, Eligible, token);
            var text = ModelSelectionText.ChatModel(draft);
            ShowInformation("This session's model", service.HasSuggestion(target.Entry.Authority.SessionId)
                ? text + " " + ModelSelectionText.SuggestionWaiting : text);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or InvalidDataException
            or UnauthorizedAccessException or OperationCanceledException)
        {
            ApplicationLog.Error(logger, exception, "Reading the selected chat's model");
            if (!disposed) { ShowFailure("This session's model is unavailable.", "The cause is unknown. No safe recovery is currently available from this message." + " Nothing was changed."); }
        }
        finally
        {
            if (draft is not null) { service.Discard(draft); }
        }
    }
}
