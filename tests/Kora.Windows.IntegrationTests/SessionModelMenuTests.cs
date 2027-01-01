using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionModelMenuTests
{
    [Fact]
    public Task CopilotPreflightKeepsTheDraftAndExplainsAnIncompatibleCliBeforeQueueing() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var preferences = new LocalProviderProfilePreferences(f.Paths);
            preferences.Save(new(ProviderService.Copilot,
                [new(ProviderService.Copilot, new("account"), new(1), new("copilot-model"), new("effort"), new("window"))]));
            var catalogue = new SessionsProviderProfileTests.CopilotChatCatalogue(f.Time);
            var app = new ProviderProfileConfigurationService(preferences, catalogue, admission, new Audit(), f.Time);
            var profiles = new SessionProviderProfileConfigurationService(workspace, f.Store, preferences, catalogue, f.Time,
                NullLogger<SessionProviderProfileConfigurationService>.Instance, app);
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            await using var settings = new NativeUxFixtureSession(Path.GetFullPath("."));
            await settings.InitializeAsync();
            settings.Main.HostedModelsEnabled = true;
            await settings.Main.PreferenceUpdate;
            settings.Main.ApplyCopilotCliStatus(new("copilot.cli", "GitHub Copilot CLI", DependencyReadiness.Incompatible,
                "GitHub Copilot CLI 1.0.121 is too old. In Settings > Models, choose Update GitHub Copilot CLI."));
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
            model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."),
                feedbackModel: settings.Main);
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "Keep this unsent message";
                await model.SubmitConversationAsync(Kora.Core.Conversation.PromptSubmissionMode.Queue);
                model.ConversationStatus.Should().StartWith("Not sent.").And.Contain("1.0.121")
                    .And.Contain(settings.Main.CopilotCliSetupAction);
                model.ConversationStatusFeedback!.Actions.Should().ContainSingle().Which.SettingsPath.Should()
                    .Be("settings.models.github-copilot.account");
                model.ComposerBody.Should().Be("Keep this unsent message");
                f.Count("conversation_messages").Should().Be(0);
                model.ShowsPendingConversation.Should().BeFalse();
            }
            finally { model.Close(); }
        });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeOnlineRowOrDetailApplyCommitsOneAuditedChatDecisionWithoutSending(bool detail)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var preferences = new LocalProviderProfilePreferences(f.Paths);
            preferences.Save(new(ProviderService.Local,
                [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
            var appBytes = preferences.Load()!.Serialize();
            var catalogue = new SessionsProviderProfileTests.CopilotChatCatalogue(f.Time);
            var app = new ProviderProfileConfigurationService(preferences, catalogue, admission, new Audit(), f.Time);
            var profiles = new SessionProviderProfileConfigurationService(workspace, f.Store, preferences, catalogue, f.Time,
                NullLogger<SessionProviderProfileConfigurationService>.Instance, app, new SeededLocalMode());
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Keep this unsent message";
            var before = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            SessionPermissionControlsTests.PrepareChatPopupTheme(window, true);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                chip.IsChecked = true;
                await view.Operation;
                var group = model.ChatModelGroups.Single(item => item.Service == ProviderService.Copilot);
                group.Title.Should().Be("GitHub Copilot · Online");
                var row = group.Rows.Single(item => item.Model is not null);
                var picker = view.FindControl<ModelPickerList>("ChatModelGroupList")!;
                if (detail)
                {
                    picker.RaiseEvent(new ModelPickerRowEventArgs(ModelPickerList.DetailsRequestedEvent, row));
                    model.IsChatModelDetailOpen.Should().BeTrue();
                    model.ChatModelDetailTitle.Should().Be("GitHub Copilot · Synthetic Copilot model");
                    (await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token)).Revision.Should().Be(before.Revision);
                    view.FindControl<Button>("ChatDetailApply")!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                }
                else { picker.RaiseEvent(new ModelPickerRowEventArgs(ModelPickerList.RowInvokedEvent, row)); }
                await view.Operation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var after = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                after.Session.Should().Be(before.Session);
                after.Revision.Should().Be(before.Revision + 1, model.Status);
                after.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
                after.Desired.Service.Should().Be(ProviderService.Copilot);
                (after.Desired.Model!.Value, after.Desired.Reasoning!.Value, after.Desired.Context!.Value)
                    .Should().Be(("copilot-model", "effort", "window"));
                ProviderAuditReceipts(f).Should().Equal(
                    (SecurityAuditOutcome.Requested, (long?)null),
                    (SecurityAuditOutcome.Requested, (long?)after.Revision),
                    (SecurityAuditOutcome.Succeeded, (long?)after.Revision));
                model.ComposerBody.Should().Be("Keep this unsent message");
                preferences.Load()!.Serialize().Should().Be(appBytes);
                f.Count("conversation_messages").Should().Be(0);
                model.ConversationMessages.Should().BeEmpty();
                model.ModelChipLabel.Should().Contain("GitHub Copilot").And.Contain("Synthetic Copilot model");
                model.ChatModelStatus.Should().BeNull();
                chip.IsChecked.Should().BeFalse("the original choice completes without another confirmation");
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyAFreshPickerChoiceReplacesAnUnconfirmedLegacyChoiceWhileARuntimeHoldStaysRefused(bool legacy)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var session = f.Request.SessionId;
            if (legacy) { await StageUnconfirmedLegacyChoice(f); }
            else { await StageRuntimeHold(f); }
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var preferences = new LocalProviderProfilePreferences(f.Paths);
            preferences.Save(new(ProviderService.Copilot,
                [new(ProviderService.Copilot, new("account"), new(1), new("copilot-model"), new("effort"), new("window"))]));
            var appBytes = preferences.Load()!.Serialize();
            var catalogue = new OnlineOnlyCatalogue(f.Time);
            var app = new ProviderProfileConfigurationService(preferences, catalogue, admission, new Audit(), f.Time);
            var profiles = new SessionProviderProfileConfigurationService(workspace, f.Store, preferences, catalogue, f.Time,
                NullLogger<SessionProviderProfileConfigurationService>.Instance, app, new SeededLocalMode());
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            model.ComposerBody = "Keep this unsent message";
            var before = await f.Store.ReadProviderProfile(session, f.Token);
            before.Held.Should().BeTrue();
            before.RequiresFreshPick.Should().Be(legacy);
            var receipts = ProviderAuditReceipts(f).Count;
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            SessionPermissionControlsTests.PrepareChatPopupTheme(window, true);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                chip.IsChecked = true;
                await view.Operation;
                if (legacy)
                {
                    model.ModelChipLabel.Should().Be("Choose a model again");
                    model.ModelChipDescription.Should().Contain("won't use the saved choice (On-device (Ollama) model)");
                }
                else { model.ModelChipLabel.Should().Be("Model change held"); }
                model.ChatModelGroups.Should().NotContain(group => group.Service == ProviderService.Local && group.Rows.Any(row => row.Model != null),
                    "no on-device model is installed");
                var row = model.ChatModelGroups.Single(item => item.Service == ProviderService.Copilot).Rows.Single(item => item.Model is not null);
                view.FindControl<ModelPickerList>("ChatModelGroupList")!
                    .RaiseEvent(new ModelPickerRowEventArgs(ModelPickerList.RowInvokedEvent, row));
                await view.Operation;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();

                var after = await f.Store.ReadProviderProfile(session, f.Token);
                if (legacy)
                {
                    after.Revision.Should().Be(before.Revision + 1, model.Status);
                    after.Held.Should().BeFalse();
                    after.RequiresFreshPick.Should().BeFalse();
                    // The deliberate online pick is the history decision; nothing was inherited from the unconfirmed change.
                    after.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
                    after.Baseline.Should().BeEquivalentTo(before.Baseline);
                    after.Desired.Service.Should().Be(ProviderService.Copilot);
                    (after.Desired.Model!.Value, after.Desired.Reasoning!.Value, after.Desired.Context!.Value)
                        .Should().Be(("copilot-model", "effort", "window"));
                    ProviderAuditReceipts(f).Should().HaveCountGreaterThan(receipts).And.EndWith((SecurityAuditOutcome.Succeeded, (long?)after.Revision));
                    model.ModelChipLabel.Should().Contain("GitHub Copilot").And.Contain("Synthetic Copilot model");
                    model.ChatModelStatus.Should().BeNull();
                }
                else
                {
                    after.Should().BeEquivalentTo(before);
                    ProviderAuditReceipts(f).Should().HaveCount(receipts);
                    model.ModelChipLabel.Should().Be("Model change held");
                }
                model.ComposerBody.Should().Be("Keep this unsent message");
                preferences.Load()!.Serialize().Should().Be(appBytes);
                f.Count("conversation_messages").Should().Be(0);
                model.ConversationMessages.Should().BeEmpty();
            }
            finally { window.Close(); model.Close(); }
        });
    }

    // A completed choice followed by an interrupted user control task, migrated from v28, is the ambiguous legacy state.
    private static async Task StageUnconfirmedLegacyChoice(InteractionStorageFixture f)
    {
        await WindowsSqliteConversationTests.FinishInitial(f);
        var session = f.Request.SessionId;
        var expected = await f.Store.ReadProviderProfile(session, f.Token);
        f.Request = new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            var binding = new ProviderProfileTuple(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"));
            await f.Store.CommitProviderProfile(f.Request, expected,
                new SessionProviderOverrides(binding.Service, binding.Model, binding.Reasoning, binding.Context, binding), static () => true, f.Token);
        }
        f.Request = InteractionStorageFixture.OriginalUserRequest(session);
        await f.RunAsync(() => f.Store.RecordControlIntentAsync(f.Request, f.Token));
        await WindowsSqliteSessionWorkspaceTests.FinishAsync(f, HostTaskState.Interrupted);
        f.RestoreVersion28Schema();
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
    }

    // An ordinary interrupted write in the current schema holds the chat without asking for a fresh pick.
    private static async Task StageRuntimeHold(InteractionStorageFixture f)
    {
        var expected = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
        f.Reopen(new FailSecondCommit());
        await f.Store.InitializeAsync(f.Token);
        f.Request = new(new(Guid.NewGuid()), f.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
        using (HostActivity.BeginRoot(f.Request, HostActivityLayer.Application, HostOperation.Request))
        {
            await f.Store.RecordControlIntentAsync(f.Request, f.Token);
            await f.Store.Invoking(store => store.CommitProviderProfile(f.Request, expected, new(ProviderService.Claude),
                static () => true, f.Token).AsTask()).Should().ThrowAsync<Exception>();
        }
        f.Reopen();
        await f.Store.InitializeAsync(f.Token);
    }

    private sealed class FailSecondCommit : IHostInteractionTransactionCheckpoint
    {
        private int commits;
        public void BeforeAudit(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction) { }
        public void BeforeCommit(Microsoft.Data.Sqlite.SqliteConnection connection, Microsoft.Data.Sqlite.SqliteTransaction transaction)
        {
            if (++commits == 2) { throw new IOException("injected commit failure"); }
        }
    }

    private sealed class OnlineOnlyCatalogue(TimeProvider time) : IProviderCapabilityCatalogue
    {
        public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
        {
            var online = await new SessionsProviderProfileTests.CopilotChatCatalogue(time).ObserveAsync(cancellationToken);
            return new(LocalProviderInstallation.Missing, online.Catalogues.Select(current => current.Service != ProviderService.Local ? current
                : new ProviderCapabilityCatalogue(ProviderService.Local, ProviderCatalogueStatus.Unavailable, null, new(1),
                    time.GetUtcNow().AddMinutes(-1), time.GetUtcNow().AddDays(1), [])).ToArray());
        }
    }

    private sealed class SeededLocalMode : ISessionProviderModeSource
    {
        internal ModelProviderMode Mode { get; set; } = ModelProviderMode.LocalOnly;
        public ModelProviderMode Observe(HostId<SessionIdentity> session) => Mode;
    }

    [Theory]
    [InlineData("private")]
    [InlineData("popup")]
    [InlineData("account")]
    [InlineData("model")]
    [InlineData("mode")]
    [InlineData("off-before")]
    [InlineData("off-during")]
    public async Task NativeOnlineChoiceCannotCommitAfterAuthorityOrExecutionChanges(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var preferences = new LocalProviderProfilePreferences(f.Paths);
            preferences.Save(new(ProviderService.Local,
                [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
            var appBytes = preferences.Load()!.Serialize();
            var catalogue = new ChangingOnlineCatalogue(f.Time);
            var app = new ProviderProfileConfigurationService(preferences, catalogue, admission, new Audit(), f.Time);
            var mode = new SeededLocalMode();
            var profiles = new SessionProviderProfileConfigurationService(workspace, f.Store, preferences, catalogue, f.Time,
                NullLogger<SessionProviderProfileConfigurationService>.Instance, app, mode);
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
            await using var settings = boundary.StartsWith("off-", StringComparison.Ordinal)
                ? new NativeUxFixtureSession(Path.GetFullPath(".")) : null;
            if (settings is not null)
            {
                await settings.InitializeAsync();
                settings.Main.HostedModelsEnabled = true;
                await settings.Main.PreferenceUpdate;
                model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."),
                    feedbackModel: settings.Main);
            }
            try
            {
                await model.RefreshAsync();
                await model.SelectAsync(model.Sessions.Single());
                model.ComposerBody = "Keep this unsent message";
                await model.OpenChatModelsAsync();
                var row = model.ChatModelGroups.Single(group => group.Service == ProviderService.Copilot)
                    .Rows.Single(item => item.Model is not null);
                var before = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                if (boundary is "off-before")
                {
                    settings!.Main.HostedModelsEnabled = false;
                    await settings.Main.PreferenceUpdate;
                }
                else
                {
                    catalogue.BeforeObservation = async () =>
                    {
                        switch (boundary)
                        {
                            case "private": access.ControlRevision++; break;
                            case "popup": model.CloseChatModels(); break;
                            case "account": catalogue.Account = new("changed-account"); break;
                            case "model": catalogue.OfferModel = false; break;
                            case "mode": mode.Mode = ModelProviderMode.Unknown; break;
                            case "off-during":
                                settings!.Main.HostedModelsEnabled = false;
                                await settings.Main.PreferenceUpdate;
                                break;
                        }
                    };
                }

                await model.ApplyChatModelAsync(row);

                var after = await f.Store.ReadProviderProfile(f.Request.SessionId, f.Token);
                after.Should().BeEquivalentTo(before);
                after.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.ExistingSessionMode);
                ProviderAuditReceipts(f).Should().NotContain(receipt => receipt.Outcome == SecurityAuditOutcome.Succeeded);
                preferences.Load()!.Serialize().Should().Be(appBytes);
                f.Count("conversation_messages").Should().Be(0);
                model.ConversationMessages.Should().BeEmpty();
                model.ChatModelStatus.Should().NotBeNullOrWhiteSpace();
                if (boundary is "off-before")
                { model.ComposerBody.Should().Be("Keep this unsent message"); }
                else
                {
                    if (boundary is "private")
                    { model.ComposerBody.Should().BeEmpty("private-source retirement still clears private content"); }
                    else { model.HasUnsentMessages.Should().BeTrue("presentation retirement must retain exact-session unsent text"); }
                    await model.RefreshAsync();
                    await model.SelectAsync(model.Sessions.Single(entry => entry.Authority.SessionId == before.Session.SessionId));
                    if (boundary is "private")
                    { model.ComposerBody.Should().BeEmpty("a new private-control epoch cannot restore retired private text"); }
                    else { model.ComposerBody.Should().Be("Keep this unsent message"); }
                }
            }
            finally { model.Close(); }
        });
    }

    private sealed class ChangingOnlineCatalogue(TimeProvider time) : IProviderCapabilityCatalogue
    {
        internal Func<Task>? BeforeObservation { get; set; }
        internal ProviderAccountId Account { get; set; } = new("account");
        internal bool OfferModel { get; set; } = true;
        public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken token)
        {
            if (BeforeObservation is { } before)
            {
                BeforeObservation = null;
                await before();
            }
            var current = await new SessionsProviderProfileTests.CopilotChatCatalogue(time).ObserveAsync(token);
            return new(current.Installation, current.Catalogues.Select(service => service.Service != ProviderService.Copilot ? service
                : new ProviderCapabilityCatalogue(service.Service, service.Status, Account, service.Revision,
                    service.ObservedAt, service.ValidUntil, OfferModel ? service.Models : [])).ToArray());
        }
    }

    private static IReadOnlyList<(SecurityAuditOutcome Outcome, long? PolicyRevision)> ProviderAuditReceipts(InteractionStorageFixture fixture)
    {
        using var connection = fixture.OpenRaw();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT json_extract(a.envelope,'$.Audit.Outcome'),json_extract(c.value,'$.Revision')
            FROM security_audit_events a
            LEFT JOIN json_each(a.envelope,'$.Changes') c ON json_extract(c.value,'$.Kind')='session-provider-profile'
            WHERE json_extract(a.envelope,'$.Audit.ActionId')='session.provider-profile' ORDER BY a.sequence;
            """;
        using var reader = command.ExecuteReader();
        var receipts = new List<(SecurityAuditOutcome Outcome, long? PolicyRevision)>();
        while (reader.Read()) { receipts.Add(((SecurityAuditOutcome)reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt64(1))); }
        return receipts;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Opening_focuses_search_and_filtering_keeps_the_list_height_and_explains_no_matches(bool dark)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local,
                [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
            var services = new ServiceCollection();
            services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
            services.AddSingleton(f.Store);
            services.AddSingleton(workspace);
            services.AddSingleton(admission);
            services.AddSingleton<ISecurityAuditLog>(new Audit());
            services.AddSingleton<TimeProvider>(f.Time);
            services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
                NullLogger<SessionProviderProfileConfigurationService>.Instance);
            ProviderProfileComposition.Configure(services);
            services.AddSingleton<IProviderCapabilityCatalogue>(new SessionsProviderProfileTests.Catalogue(f.Time));
            await using var provider = services.BuildServiceProvider();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            SessionPermissionControlsTests.PrepareChatPopupTheme(window, dark);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                window.UpdateLayout();
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                var search = view.FindControl<TextBox>("ChatModelSearchBox")!;
                var scroll = view.FindControl<ScrollViewer>("ChatModelScroll")!;
                var noMatches = view.FindControl<Kora.Controls.ModelPickerList>("ChatModelGroupList")!.FindControl<TextBlock>("NoSearchMatches")!;
                void Layout()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                // Settle activation first: its focus-scope restore would otherwise clear focus set after opening.
                Layout();
                chip.IsChecked = true;
                Layout();
                await view.Operation;
                Layout();
                search.IsFocused.Should().BeTrue("keyboard users land in the popup's search box");
                model.ChatModelGroups.Should().NotBeEmpty();
                var opened = scroll.Bounds.Height;
                model.IsChatModelListOpen.Should().BeTrue();
                scroll.IsEffectivelyVisible.Should().BeTrue();
                opened.Should().BeGreaterThan(0);
                noMatches.IsVisible.Should().BeFalse();
                var backing = (Border)view.FindControl<Popup>("ModelMenu")!.Child!;
                backing.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.IsEffectivelyVisible && !button.GetVisualAncestors().Contains(scroll))
                    .Should().BeEmpty("the normal list offers only model rows and their inline actions");
                view.FindControl<Button>("ChatModelResetPins")!.IsVisible.Should().BeFalse("the saved pins are readable");
                SessionPermissionControlsTests.ChatBrushColor(backing.Background).Should()
                    .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraSurfaceBrush"));
                SessionPermissionControlsTests.ChatBrushColor(backing.Background).A.Should().Be(255);
                var picker = view.FindControl<Kora.Controls.ModelPickerList>("ChatModelGroupList")!;
                var rows = picker.GetVisualDescendants().OfType<Button>()
                    .Where(button => !button.Classes.Contains("icon") && button.DataContext is ChatModelRow).ToArray();
                var current = rows.First(button => button.DataContext is ChatModelRow { IsCurrent: true, Enabled: true, Model: not null });
                var unavailable = rows.First(button => button.DataContext is ChatModelRow { Enabled: false });
                var currentRow = (ChatModelRow)current.DataContext!;
                var badges = current.GetVisualDescendants().OfType<TextBlock>()
                    .Single(text => string.Equals(text.Text, currentRow.Badges, StringComparison.Ordinal));
                var choice = model.ModelChipDescription;
                var invoked = 0;
                picker.RowInvoked += (_, _) => invoked++;
                picker.PinToggled += (_, _) => invoked++;
                picker.DetailsRequested += (_, _) => invoked++;
                var root = TopLevel.GetTopLevel(current)!;
                foreach (var row in new[] { current, unavailable })
                {
                    row.BringIntoView();
                    Layout();
                    var bounds = row.Bounds;
                    var presenter = SessionPermissionControlsTests.ChatRowPresenter(row);
                    var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), root)!.Value;
                    root.MouseMove(point);
                    SessionPermissionControlsTests.RenderChatPopup(root);
                    SessionPermissionControlsTests.ChatBrushColor(presenter.Background).Should().Be(row.IsEnabled
                        ? SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentBrush") : Colors.Transparent,
                        "row {0} pointer state {1} at {2} in {3}, bounds {4}, padding {5}",
                        ((ChatModelRow)row.DataContext!).Label, row.IsPointerOver, point, root.GetType().Name, row.Bounds, row.Padding);
                    if (row.IsEnabled)
                    {
                        SessionPermissionControlsTests.ChatBrushColor(badges.Foreground).Should()
                            .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentForegroundBrush"));
                    }
                    root.MouseMove(new Point(1, 1));
                    root.FocusManager!.Focus(null);
                    SessionPermissionControlsTests.RenderChatPopup(root);
                    SessionPermissionControlsTests.ChatBrushColor(presenter.Background).Should().Be(Colors.Transparent);
                    if (row.IsEnabled)
                    {
                        row.Focus(NavigationMethod.Tab).Should().BeTrue();
                        SessionPermissionControlsTests.RenderChatPopup(root);
                        SessionPermissionControlsTests.ChatBrushColor(presenter.Background).Should()
                            .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentBrush"));
                        SessionPermissionControlsTests.ChatBrushColor(presenter.BorderBrush).Should()
                            .Be(SessionPermissionControlsTests.ChatResourceColor(window, "KoraAccentForegroundBrush"));
                        root.FocusManager.Focus(null);
                    }
                    row.Bounds.Should().Be(bounds);
                }
                badges.Text.Should().Contain("Current");
                badges.IsEffectivelyVisible.Should().BeTrue();
                current.DataContext.Should().BeSameAs(currentRow);
                model.ModelChipDescription.Should().Be(choice, "hover and focus never commit a different model");
                invoked.Should().Be(0);

                search.Text = "no such model";
                Layout();
                model.ChatModelGroups.Should().BeEmpty();
                scroll.Bounds.Height.Should().BeGreaterThanOrEqualTo(opened, "filtering must not move the search box");
                (noMatches.IsVisible, noMatches.Text).Should().Be((true, "No models match \"no such model\". Clear the search to see every model."));

                search.Text = "next";
                Layout();
                model.ChatModelGroups.Should().ContainSingle();
                noMatches.IsVisible.Should().BeFalse();
                scroll.Bounds.Height.Should().BeGreaterThanOrEqualTo(opened);

                chip.IsChecked = false;
                Layout();
                model.ChatModelSearch.Should().BeEmpty();
                scroll.IsSet(Avalonia.Layout.Layoutable.MinHeightProperty).Should().BeFalse("the next opening measures a fresh list");
            }
            finally { window.Close(); model.Close(); }
        });
    }

    [Fact]
    public async Task Chip_menus_close_from_their_chip_and_with_Escape()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
            await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
            var services = new ServiceCollection();
            services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
            services.AddSingleton(f.Store);
            services.AddSingleton(workspace);
            services.AddSingleton(admission);
            services.AddSingleton<ISecurityAuditLog>(new Audit());
            services.AddSingleton<TimeProvider>(f.Time);
            services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
                NullLogger<SessionProviderProfileConfigurationService>.Instance);
            ProviderProfileComposition.Configure(services);
            services.AddSingleton<IProviderCapabilityCatalogue>(new SessionsProviderProfileTests.Catalogue(f.Time));
            await using var provider = services.BuildServiceProvider();
            var sink = new WindowsSqliteEvidenceSink(f.Paths);
            sink.Initialize();
            var model = new SessionsViewModel(workspace,
                new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
                access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 1200, Height = 900 };
            SessionPermissionControlsTests.PrepareChatPopupTheme(window, true);
            window.Show();
            HeadlessSession.SetActivation(window, true);
            try
            {
                Dispatcher.UIThread.RunJobs();
                // Headless pointer input uses the last rendered hit-test tree, not just the measured layout.
                SessionPermissionControlsTests.RenderChatPopup(window);
                var chip = view.FindControl<ToggleButton>("ModelChip")!;
                var menu = view.FindControl<Popup>("ModelMenu")!;
                var centre = chip.TranslatePoint(new Avalonia.Point(chip.Bounds.Width / 2, chip.Bounds.Height / 2), window)!.Value;
                var hit = window.InputHitTest(centre) as Visual;
                (hit?.GetSelfAndVisualAncestors().Contains(chip) == true).Should().BeTrue("the model chip must receive the first click");
                async Task Click()
                {
                    window.MouseDown(centre, Avalonia.Input.MouseButton.Left);
                    window.MouseUp(centre, Avalonia.Input.MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    await view.Operation;
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                }

                await Click();
                (chip.IsChecked, menu.IsOpen).Should().Be((true, true), "the first click opens the model menu");
                await Click();
                (chip.IsChecked, menu.IsOpen).Should().Be((false, false), "clicking the chip again closes the menu instead of reopening it");

                await Click();
                menu.IsOpen.Should().BeTrue();
                view.FindControl<TextBox>("ChatModelSearchBox")!.IsFocused.Should().BeTrue();
                window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                (chip.IsChecked, menu.IsOpen).Should().Be((false, false), "Escape closes the model menu for keyboard users");
                chip.IsFocused.Should().BeTrue("focus returns to the chip that opened the menu");

                var permissionChip = view.FindControl<ToggleButton>("PermissionChip")!;
                var permissionMenu = view.FindControl<Popup>("PermissionMenu")!;
                permissionChip.IsChecked = true;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                view.FindControl<Button>("PermissionApproveAll")!.Focus().Should().BeTrue();
                window.KeyPressQwerty(Avalonia.Input.PhysicalKey.Escape, Avalonia.Input.RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                (permissionChip.IsChecked, permissionMenu.IsOpen).Should().Be((false, false), "Escape closes the permission menu too");
                permissionChip.IsFocused.Should().BeTrue();
            }
            finally { window.Close(); model.Close(); }
        });
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
