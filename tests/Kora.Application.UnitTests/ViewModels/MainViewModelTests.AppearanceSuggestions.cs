using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.ViewModels;
using Kora.Core.Configuration;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task ExactSettingWriterFailureReportsUnconfirmedWithoutRetryOrModelInvocation()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var (store, adapter) = BindSpeechSuggestions(f);
        adapter.Answer = "set settings.appearance.theme-and-reading.theme to dark";
        await SubmitSpeechSuggestion(f, store, voice: false);
        await f.RunAsync("review setting suggestion settings.appearance.theme-and-reading.theme");
        f.AppearancePreferences.SaveException = new IOException("synthetic setting save failure");
        await f.RunAsync("confirm setting change settings.appearance.theme-and-reading.theme");
        main.ResponseTitle.Should().Be("Setting not confirmed.", main.ResponseBody);
        f.AppearancePreferences.LoadThemeMode().Should().BeNull();
        f.Audit.Events.Should().Contain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Failed);
        f.Audit.Events.Should().NotContain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        adapter.Calls.Should().Be(1);
    }

    [Fact]
    public async Task ExactSettingConfirmationDoesNotPublishLateSuccessAfterItsDurableReceipt()
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var (store, adapter) = BindSpeechSuggestions(f);
        adapter.Answer = "set settings.appearance.theme-and-reading.theme to dark";
        await SubmitSpeechSuggestion(f, store, voice: false);
        await f.RunAsync("review setting suggestion settings.appearance.theme-and-reading.theme");
        f.Audit.BeforeWrite = audit =>
        {
            if (audit.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded)
            { main.BindCallOwnershipGate(static () => true); }
        };
        await f.RunAsync("confirm setting change settings.appearance.theme-and-reading.theme");
        main.ResponseTitle.Should().NotBe("Setting saved.");
        f.AppearancePreferences.LoadThemeMode().Should().Be(ApplicationThemeMode.Dark);
        f.Audit.Events.Should().ContainSingle(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("timingSuggestionWork", "review setting suggestion settings.appearance.theme-and-reading.theme")]
    [InlineData("appearanceSuggestionPersistence", "review setting suggestion settings.appearance.theme-and-reading.theme")]
    [InlineData("detailPresentationSuggestionWork", "review setting suggestion settings.appearance.theme-and-reading.theme")]
    [InlineData("quietHoursSuggestionWork", "review setting suggestion settings.appearance.theme-and-reading.theme")]
    [InlineData("ordinaryDeadlineSuggestionWork", "review setting suggestion settings.appearance.theme-and-reading.theme")]
    [InlineData("timingSuggestionWork", "microphone status")]
    [InlineData("consentPersistence", "microphone status")]
    [InlineData("timingSuggestionWork", "review manual startup tray")]
    public async Task ExactCommandAdmissionDoesNotCompeteWithAnUnjoinedOwnedConfigurationOperation(string fieldName, string command)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var field = typeof(MainViewModel).GetField(fieldName,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var original = field.GetValue(main);
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var before = f.Audit.Events.Count;
        try
        {
            field.SetValue(main, pending.Task);
            await f.RunAsync(command);
            (main.ResponseBody + main.Transcript).Should().Contain("Wait for the current");
            f.Audit.Events.Should().HaveCount(before);
            f.AppearancePreferences.LoadThemeMode().Should().BeNull();
            f.AudioPreferences.SavedMicrophoneId.Should().BeNull();
        }
        finally { pending.SetResult(); field.SetValue(main, original); }
    }

    [Theory]
    [InlineData("review setting suggestion", false)]
    [InlineData("review setting suggestion unknown.setting", false)]
    [InlineData("confirm setting change settings.speech-audio.output.voice", false)]
    [InlineData("cancel setting review settings.appearance.theme-and-reading.theme extra", false)]
    [InlineData("Kora, review setting suggestion settings.responses.presentation.detail-presentation extra", false)]
    [InlineData("confirm setting change settings.speech-audio.output.voice", true)]
    public async Task MalformedExactSettingCommandsNeverFallThroughToAModelOrPreferenceWrite(string input, bool reviewed)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        var (store, adapter) = BindSpeechSuggestions(f);
        adapter.Answer = "set settings.appearance.theme-and-reading.theme to dark";
        await SubmitSpeechSuggestion(f, store, voice: false);
        if (reviewed) { await f.RunAsync("review setting suggestion settings.appearance.theme-and-reading.theme"); }
        var auditCount = f.Audit.Events.Count;
        await f.RunAsync(input);
        main.ResponseTitle.Should().Be("Setting review unavailable.");
        f.AppearancePreferences.LoadThemeMode().Should().BeNull();
        f.Audit.Events.Should().HaveCount(auditCount);
        adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("wrong-confirm")]
    [InlineData("wrong-cancel")]
    [InlineData("source")]
    [InlineData("settings")]
    [InlineData("privacy")]
    [InlineData("owner")]
    [InlineData("consent")]
    [InlineData("readback")]
    [InlineData("call")]
    public async Task ExactSettingCommandReviewRejectsChangedAuthorityWithoutAdditionalWrites(string loss)
    {
        var f = await Fixture.CreateInitializedAsync();
        await using var main = f.ViewModel;
        if (!main.IsVoiceEnabled) { await main.ToggleListeningCommand.ExecuteAsync(); }
        var (store, adapter) = BindSpeechSuggestions(f);
        adapter.Answer = "set settings.appearance.theme-and-reading.theme to dark\nset settings.appearance.theme-and-reading.reader-text-scale to 125";
        await SubmitSpeechSuggestion(f, store, voice: true);
        await DeliverMicrophoneCommandAsync(f, "review setting suggestion settings.appearance.theme-and-reading.theme");
        main.ResponseTitle.Should().Be("Review exact setting suggestion.", main.ResponseBody);
        if (loss is "cancel") { await f.RunAsync("cancel setting review settings.appearance.theme-and-reading.theme"); }
        if (loss is "wrong-cancel") { await f.RunAsync("cancel setting review settings.appearance.theme-and-reading.reader-text-scale"); }
        if (loss is "source") { store.RequestMessage = store.RequestMessage! with { Body = "changed exact source" }; }
        if (loss is "settings") { await f.RunAsync("set settings.appearance.theme-and-reading.theme to light"); }
        if (loss is "privacy") { f.PrivacyObservation.Current = f.PrivacyObservation.Current with { TopologyRevision = 2 }; }
        if (loss is "owner") { main.BindCallOwnershipGate(static () => false); }
        if (loss is "consent") { await main.SetVoiceConsentAsync(false); }
        if (loss is "call") { f.CallState.SetState(Kora.Core.Communication.CallState.Active); }
        if (loss is "readback") { f.TextToSpeech.SpeakCompletionException = new IOException("synthetic playback failed"); }
        var before = f.Audit.Events.Count;
        await f.RunAsync(loss is "wrong-confirm" ? "confirm setting change settings.appearance.theme-and-reading.reader-text-scale" : "confirm setting change settings.appearance.theme-and-reading.theme");
        main.ResponseTitle.Should().NotBe("Setting saved.");
        f.AppearancePreferences.LoadThemeMode().Should().Be(loss is "settings" ? ApplicationThemeMode.Light : null);
        f.AppearancePreferences.LoadReaderTextScalePercent().Should().BeNull();
        f.Audit.Events.Should().HaveCount(before);
        adapter.Calls.Should().Be(1);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public async Task EveryRegisteredAppearanceMemberHasAReviewedExactCommandRoute(bool sourceVoice, bool reviewVoice, bool confirmVoice)
    {
        foreach (var descriptor in Kora.Core.Configuration.RegisteredSettings.RegisteredSettingRegistry.Settings
            .Where(item => item.Setting != Kora.Core.Configuration.RegisteredSettings.RegisteredSetting.ResponseTimeout
                && item.Id.StartsWith("settings.appearance.", StringComparison.Ordinal)))
        {
            var f = await Fixture.CreateInitializedAsync();
            await using var main = f.ViewModel;
            if ((sourceVoice || reviewVoice || confirmVoice) && !main.IsVoiceEnabled)
            { await main.ToggleListeningCommand.ExecuteAsync(); }
            var appearance = AppearanceOptionRegistry.Options.Single(item => string.Equals(item.Id, descriptor.Id, StringComparison.Ordinal));
            AppearanceValue next = appearance.Default switch
            {
                AppearanceValue.Theme => new AppearanceValue.Theme(ApplicationThemeMode.Dark),
                AppearanceValue.Toggle toggle => new AppearanceValue.Toggle(!toggle.Value),
                AppearanceValue.Number number => new AppearanceValue.Number(number.Value == appearance.Maximum
                    ? appearance.Minimum!.Value : appearance.Maximum!.Value),
                _ => throw new InvalidOperationException("Unknown registered appearance value."),
            };
            var (store, adapter) = BindSpeechSuggestions(f);
            adapter.Answer = $"set {descriptor.Id} to {AppearanceCommand.Format(next)}";
            await SubmitSpeechSuggestion(f, store, sourceVoice);
            f.TextToSpeech.ClearSpokenResponse();
            var before = f.Audit.Events.Count;
            if (reviewVoice) { await DeliverMicrophoneCommandAsync(f, "review setting suggestion " + descriptor.Id); }
            else { await f.RunAsync("review setting suggestion " + descriptor.Id); }
            main.ResponseTitle.Should().Be("Review exact setting suggestion.", main.ResponseBody);
            main.ResponseBody.Should().Contain("proposed " + AppearanceCommand.Format(next)).And.Contain("shared device-local")
                .And.NotContain("Response-window inactivity");
            f.Audit.Events.Should().HaveCount(before);
            if (sourceVoice || reviewVoice) { f.TextToSpeech.SpokenText.Should().Be(main.ResponseBody); }
            if (confirmVoice) { await DeliverMicrophoneCommandAsync(f, "confirm setting change " + descriptor.Id); }
            else { await f.RunAsync("confirm setting change " + descriptor.Id); }
            if (appearance.Option == AppearanceOption.ReaderTextScale && (sourceVoice || reviewVoice) && !confirmVoice)
            {
                main.ResponseTitle.Should().Be("Setting not confirmed.");
                f.AppearancePreferences.LoadReaderTextScalePercent().Should().BeNull();
                f.Audit.Events.Should().HaveCount(before);
                continue;
            }
            main.ResponseTitle.Should().Be("Setting saved.", main.ResponseBody);
            var restored = new AppearanceConfigurationService(f.AppearancePreferences, f.Audit,
                NullLogger<AppearanceConfigurationService>.Instance);
            restored.Get(appearance.Option).Value.Should().Be(next);
            foreach (var other in AppearanceOptionRegistry.Options.Where(item => item.Option != appearance.Option))
            { restored.Get(other.Option).IsSaved.Should().BeFalse(); }
            f.Audit.Events.Skip(before).Select(item => item.Outcome).Should().Equal(
                Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
            f.Audit.Events.Skip(before).Should().OnlyContain(item => item.Initiator == (sourceVoice || reviewVoice || confirmVoice
                ? Kora.Core.Auditing.SecurityAuditInitiator.VoiceCommand : Kora.Core.Auditing.SecurityAuditInitiator.TypedCommand));
            adapter.Calls.Should().Be(1);
        }
    }

    private static ConversationMessage AppearanceSuggestionMessage(bool reader = false, RequestOrigin origin = RequestOrigin.LocalUi)
    {
        var request = HostRequest.Create(origin);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        return new(request, new(1), 1, 3, DateTimeOffset.UtcNow, "Suggest a more readable appearance.",
            ModelTurnOutcome.Succeeded, ModelTurnReason.None)
        {
            Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
            AssistantResponse = new(provenance, reader ? "set settings.appearance.theme-and-reading.reader-text-scale to 125" : "set settings.appearance.theme-and-reading.theme to dark"),
        };
    }

    private static HostActivity AppearanceSuggestionInput(ConversationMessage message) =>
        HostActivity.BeginRoot(new(new(Guid.NewGuid()), message.Request.SessionId, new(Guid.NewGuid()),
            RequestOrigin.LocalUi), HostActivityLayer.Desktop, HostOperation.Request);

    [Theory]
    [InlineData(AppearanceOption.PresenceDisplay, "false")]
    [InlineData(AppearanceOption.PresenceDisplay, "true")]
    [InlineData(AppearanceOption.ReducedMotion, "false")]
    [InlineData(AppearanceOption.ReducedMotion, "true")]
    [InlineData(AppearanceOption.PresenceTimeout, "1")]
    [InlineData(AppearanceOption.PresenceTimeout, "60")]
    [InlineData(AppearanceOption.PresenceSize, "240")]
    [InlineData(AppearanceOption.PresenceSize, "600")]
    [InlineData(AppearanceOption.DotSize, "50")]
    [InlineData(AppearanceOption.DotSize, "200")]
    [InlineData(AppearanceOption.DotDensity, "25")]
    [InlineData(AppearanceOption.DotDensity, "200")]
    [InlineData(AppearanceOption.MovementSpeed, "25")]
    [InlineData(AppearanceOption.MovementSpeed, "200")]
    [InlineData(AppearanceOption.SpeechScaling, "false")]
    [InlineData(AppearanceOption.SpeechScaling, "true")]
    [InlineData(AppearanceOption.SpeechScaleAmount, "0")]
    [InlineData(AppearanceOption.SpeechScaleAmount, "200")]
    public async Task PresenceSuggestionConfirmationUpdatesOnlyExactSavedOptionAndExistingPresenceConsumer(
        AppearanceOption option, string value)
    {
        var f = await Fixture.CreateInitializedAsync();
        try
        {
            var descriptor = AppearanceOptionRegistry.Get(option);
            var message = AppearanceSuggestionMessage();
            message = message with { AssistantResponse = message.AssistantResponse! with
                { Body = $"set {descriptor.Id} to {value}" } };
            var restored = new AppearanceConfigurationService(f.AppearancePreferences, f.Audit,
                NullLogger<AppearanceConfigurationService>.Instance);
            var before = restored.Get(option);
            var changesValue = !string.Equals(AppearanceCommand.Format(before.Value), value, StringComparison.Ordinal);
            var auditCount = f.Audit.Events.Count;
            AppearanceSuggestionReview review;
            using (AppearanceSuggestionInput(message))
            {
                review = await f.ViewModel.ReviewAppearanceSuggestionAsync(message, () => true,
                    _ => Task.CompletedTask, TestContext.Current.CancellationToken);
                review.Description.Should().Contain($"current {AppearanceCommand.Format(before.Value)} (default)")
                    .And.Contain($"proposed {value} {descriptor.Units}").And.Contain("shared device-local");
                restored.Get(option).Should().Be(before);
                f.Audit.Events.Should().HaveCount(auditCount);
            }
            using (review)
            using (AppearanceSuggestionInput(message))
            {
                (await f.ViewModel.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken))
                    .Outcome.Should().Be(changesValue ? AppearanceApplyOutcome.Applied : AppearanceApplyOutcome.Unchanged);
                await f.ViewModel.Invoking(model => model.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken))
                    .Should().ThrowAsync<InvalidOperationException>();
            }
            AppearanceValue consumer = option switch
            {
                AppearanceOption.PresenceDisplay => new AppearanceValue.Toggle(f.ViewModel.IsPresenceDisplayEnabled),
                AppearanceOption.ReducedMotion => new AppearanceValue.Toggle(f.ViewModel.IsReducedMotionEnabled),
                AppearanceOption.PresenceTimeout => new AppearanceValue.Number(f.ViewModel.PresenceTimeoutSeconds),
                AppearanceOption.PresenceSize => new AppearanceValue.Number(f.ViewModel.PresenceSizePixels),
                AppearanceOption.DotSize => new AppearanceValue.Number(f.ViewModel.PresenceDotSizePercent),
                AppearanceOption.DotDensity => new AppearanceValue.Number(f.ViewModel.PresenceDotDensityPercent),
                AppearanceOption.MovementSpeed => new AppearanceValue.Number(f.ViewModel.PresenceMovementSpeedPercent),
                AppearanceOption.SpeechScaling => new AppearanceValue.Toggle(f.ViewModel.IsPresenceSpeechScalingEnabled),
                AppearanceOption.SpeechScaleAmount => new AppearanceValue.Number(f.ViewModel.PresenceSpeechScaleAmountPercent),
                _ => throw new ArgumentOutOfRangeException(nameof(option)),
            };
            AppearanceCommand.Format(consumer).Should().Be(value);
            restored.Reload();
            foreach (var item in AppearanceOptionRegistry.Options)
            {
                var state = restored.Get(item.Option);
                state.IsSaved.Should().Be(item.Option == option && changesValue);
                state.Value.Should().Be(item.Option == option ? consumer : item.Default);
            }
            if (changesValue)
            {
                f.Audit.Events.Skip(auditCount).Select(item => item.Outcome).Should()
                    .Equal(Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
            }
            else { f.Audit.Events.Should().HaveCount(auditCount, "confirming the current default preserves the writer's no-op behavior"); }

            f.TextToSpeech.SpokenText.Should().BeNull();
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData(AppearanceOption.PresenceDisplay, "false")]
    [InlineData(AppearanceOption.ReducedMotion, "true")]
    [InlineData(AppearanceOption.PresenceTimeout, "60")]
    [InlineData(AppearanceOption.PresenceSize, "600")]
    [InlineData(AppearanceOption.DotSize, "50")]
    [InlineData(AppearanceOption.DotDensity, "25")]
    [InlineData(AppearanceOption.MovementSpeed, "50")]
    [InlineData(AppearanceOption.SpeechScaling, "false")]
    [InlineData(AppearanceOption.SpeechScaleAmount, "200")]
    public async Task PresenceSuggestionRequiresOriginalLocalSourceAndSurfacesWriteFailureWithoutRetry(
        AppearanceOption option, string value)
    {
        var f = await Fixture.CreateInitializedAsync();
        try
        {
            var descriptor = AppearanceOptionRegistry.Get(option);
            var beforeAudit = f.Audit.Events.Count;
            foreach (var origin in new[] { RequestOrigin.ActivatedVoice, RequestOrigin.HostSystem })
            {
                var denied = AppearanceSuggestionMessage(origin: origin);
                denied = denied with { AssistantResponse = denied.AssistantResponse! with { Body = $"set {descriptor.Id} to {value}" } };
                using (AppearanceSuggestionInput(denied))
                {
                    await f.ViewModel.Invoking(model => model.ReviewAppearanceSuggestionAsync(denied, () => true,
                        _ => Task.CompletedTask, TestContext.Current.CancellationToken)).Should().ThrowAsync<Exception>();
                }
            }
            f.Audit.Events.Should().HaveCount(beforeAudit);
            var message = AppearanceSuggestionMessage();
            message = message with { AssistantResponse = message.AssistantResponse! with { Body = $"set {descriptor.Id} to {value}" } };
            AppearanceSuggestionReview review;
            using (AppearanceSuggestionInput(message))
            {
                review = await f.ViewModel.ReviewAppearanceSuggestionAsync(message, () => true,
                    _ => Task.CompletedTask, TestContext.Current.CancellationToken);
            }
            f.AppearancePreferences.SaveException = new IOException("Synthetic preference write unavailable.");
            using (review)
            using (AppearanceSuggestionInput(message))
            {
                var result = await f.ViewModel.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken);
                result.Outcome.Should().Be(AppearanceApplyOutcome.Failed);
                result.Error.Should().Be("The appearance change failed or its saved outcome could not be confirmed. Check the current saved setting and audit records before making another change.");
                result.State.Value.Should().Be(descriptor.Default);
                review.Available.Should().BeFalse();
                await f.ViewModel.Invoking(model => model.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken))
                    .Should().ThrowAsync<InvalidOperationException>();
            }
            var restored = new AppearanceConfigurationService(f.AppearancePreferences, f.Audit,
                NullLogger<AppearanceConfigurationService>.Instance);
            foreach (var item in AppearanceOptionRegistry.Options)
            {
                restored.Get(item.Option).IsSaved.Should().BeFalse();
                restored.Get(item.Option).Value.Should().Be(item.Default);
            }
            f.Audit.Events.Skip(beforeAudit).Select(item => item.Outcome).Should()
                .Equal(Kora.Core.Auditing.SecurityAuditOutcome.Requested, Kora.Core.Auditing.SecurityAuditOutcome.Failed);

            f.TextToSpeech.SpokenText.Should().BeNull();
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AppearanceSuggestionConfirmationPublishesSameSharedNativeEffectsWithoutModelCalls(bool reader)
    {
        var f = await Fixture.CreateInitializedAsync();
        var message = AppearanceSuggestionMessage(reader);
        AppearanceSuggestionReview review;
        using (AppearanceSuggestionInput(message))
        {
            review = await f.ViewModel.ReviewAppearanceSuggestionAsync(message, () => true,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
            f.AppearancePreferences.SavedMode.Should().BeNull();
            f.AppearancePreferences.ReaderTextScalePercent.Should().BeNull();
        }
        using (review)
        using (AppearanceSuggestionInput(message))
        {
            var result = await f.ViewModel.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken);
            result.Outcome.Should().Be(AppearanceApplyOutcome.Applied);
            if (reader)
            {
                f.AppearancePreferences.ReaderTextScalePercent.Should().Be(125);
                f.ViewModel.ReaderTextScalePercent.Should().Be(125);
            }
            else
            {
                f.AppearancePreferences.SavedMode.Should().Be(ApplicationThemeMode.Dark);
                f.ViewModel.ThemeMode.Should().Be(ApplicationThemeMode.Dark);
            }
            f.ViewModel.IsReaderTypographyUpdatePending.Should().BeFalse();

        }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("owner")]
    [InlineData("revision")]
    [InlineData("binding")]
    [InlineData("locked")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("disposed")]
    public async Task AppearanceSuggestionConfirmationKeepsCapturedHostAndCallGates(string loss)
    {
        var f = await Fixture.CreateInitializedAsync();
        long revision = 1;
        f.ViewModel.BindCallOwnershipGate(() => true, () => revision);
        var message = AppearanceSuggestionMessage();
        message = message with { AssistantResponse = message.AssistantResponse! with { Body = "set settings.appearance.presence.movement-speed to 50" } };
        AppearanceSuggestionReview review;
        using (AppearanceSuggestionInput(message))
        {
            review = await f.ViewModel.ReviewAppearanceSuggestionAsync(message, () => true,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        switch (loss)
        {
            case "owner": f.ViewModel.BindCallOwnershipGate(() => false); break;
            case "revision": revision++; break;
            case "binding": f.ViewModel.BindCallOwnershipGate(() => true, () => revision); break;
            case "locked": f.Session.IsUnlocked = false; break;
            case "privacy": f.PrivacyObservation.Current = f.PrivacyObservation.Current with
                { TopologyRevision = f.PrivacyObservation.Current.TopologyRevision + 1 }; break;
            case "call":
                await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision,
                    TestContext.Current.CancellationToken);
                break;
            case "disposed": await f.ViewModel.DisposeAsync(); break;
        }
        using (review)
        using (AppearanceSuggestionInput(message))
        {
            review.Available.Should().BeFalse();
            await f.ViewModel.Invoking(model => model.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>();
            f.AppearancePreferences.SavedPresenceMovementSpeedPercent.Should().BeNull();
            review.Description.Should().BeEmpty();
        }
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task AppearanceSuggestionDisposalJoinsPendingConfirmationAndRetiresLateWrite()
    {
        var f = await Fixture.CreateInitializedAsync();
        var message = AppearanceSuggestionMessage(reader: true);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var confirming = false;
        async Task Validate(CancellationToken token)
        {
            if (!confirming) { return; }
            entered.TrySetResult();
            await release.Task.WaitAsync(token);
        }
        AppearanceSuggestionReview review;
        using (AppearanceSuggestionInput(message))
        {
            review = await f.ViewModel.ReviewAppearanceSuggestionAsync(message, () => true, Validate,
                TestContext.Current.CancellationToken);
        }
        using (review)
        using (AppearanceSuggestionInput(message))
        {
            confirming = true;
            var confirmation = f.ViewModel.ConfirmAppearanceSuggestionAsync(review, TestContext.Current.CancellationToken);
            await entered.Task;
            f.ViewModel.IsReaderTypographyUpdatePending.Should().BeTrue();
            var openingReader = f.ViewModel.EnsureReaderTypographyAvailable;
            openingReader.Should().Throw<InvalidOperationException>();
            var disposal = f.ViewModel.DisposeAsync().AsTask();
            disposal.IsCompleted.Should().BeFalse();
            release.TrySetResult();
            await confirmation.Invoking(task => task).Should().ThrowAsync<InvalidOperationException>();
            await disposal.Invoking(task => task).Should().ThrowAsync<InvalidOperationException>();
            f.AppearancePreferences.ReaderTextScalePercent.Should().BeNull();
        }
    }
}
