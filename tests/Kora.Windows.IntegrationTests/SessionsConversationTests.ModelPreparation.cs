using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Application.Interaction;
using Kora.Application.Voice;
using Kora.Core.Conversation;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Dependencies;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsConversationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Visible_preparation_upgrades_only_proven_legacy_policy_and_next_native_request_uses_the_actual_choice(bool legacy)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            using var source = new WindowsOllamaModelSource(new Dependencies.WindowsOllamaModelSourceTests.Runtime(storage.Time.Now),
                storage.Time, NullLogger<WindowsOllamaModelSource>.Instance);
            var receipt = (await source.ReadAsync(storage.Token))!;
            var modelEntry = receipt.Catalogue.Models.Single();
            var current = ProviderProfileRules.Bind(new(ProviderService.Local, receipt.Catalogue.Account!, receipt.Catalogue.Revision,
                modelEntry.Id, new("default"), new("bounded")), receipt.Catalogue, storage.Time.Now)!;
            var oldBinding = ProviderModelBinding.Compute(ProviderService.Local, current.Account, current.Model,
                [new(new("off"), "Off", false)], [new(new("bounded"), "Host bounded", true)],
                ["digest=" + receipt.Digests[current.Model.Value].ToUpperInvariant()]);
            var old = current with { Reasoning = new("off"), ModelBinding = legacy ? oldBinding : current.ModelBinding };
            var preferences = new LocalProviderProfilePreferences(storage.Paths);
            preferences.Save(new(ProviderService.Local, [current]));
            var original = await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token);
            var write = new HostRequest(new(Guid.NewGuid()), storage.Request.SessionId, new(Guid.NewGuid()), RequestOrigin.LocalUi);
            using (var root = HostActivity.BeginRoot(write, HostActivityLayer.Application, HostOperation.Request))
            {
                await storage.Store.RecordControlIntentAsync(write, storage.Token);
                await storage.Store.CommitProviderProfile(write, original, new SessionProviderProfileUpdate(
                    new(ProviderService.Local, old.Model, old.Reasoning, old.Context, old),
                    SessionHostedProcessingAuthorization.AllowEligibleHistory), static () => true, null, storage.Token);
            }
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."));
            await native.InitializeAsync();
            native.Main.LocalModelsEnabled = true;
            await native.Main.PreferenceUpdate;
            var adapter = new ThinkingRequestAdapter();
            await using var composed = new Composition(storage, adapter: adapter, localRequestCatalogue: new ReceiptCatalogue(receipt, storage.Time.Now),
                upgradeLegacyThinking: source.UpgradeLegacyThinking, localSelection: modelEntry.Selection);
            var model = composed.Model;
            model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No built-in command is expected."), feedbackModel: native.Main);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 900, Height = 700 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                await view.ModelPreparationOperation;
                var saved = await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token);
                saved.Desired.Reasoning!.Value.Should().Be(legacy ? "default" : "off", model.Status);
                saved.Revision.Should().Be(legacy ? 2 : 1);
                saved.HostedProcessing.Should().Be(SessionHostedProcessingAuthorization.AllowEligibleHistory);
                model.ModelChipLabel.Should().Contain(legacy ? "Thinking: model default" : "Thinking off");
                model.ComposerBody = "Answer this original message";
                await model.SubmitConversationAsync(PromptSubmissionMode.Queue);
                adapter.Calls.Should().Be(1, model.Status);
                using var sent = System.Text.Json.JsonDocument.Parse(adapter.Wire!);
                sent.RootElement.TryGetProperty("think", out var thinking).Should().Be(!legacy);
                if (!legacy) { thinking.GetBoolean().Should().BeFalse(); }
                model.ConversationMessages.Should().ContainSingle().Which.AssistantResponse!.Body.Should().Be("Genuine visible answer");
            }
            finally { window.Close(); }
        });
    }

    private sealed class ReceiptCatalogue(WindowsOllamaModelReceipt receipt, DateTimeOffset now) : IProviderCapabilityCatalogue
    {
        public Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken token) =>
            Task.FromResult(new ProviderCatalogueObservation(LocalProviderInstallation.Installed,
                new[] { ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex }
                    .Select(service => service == ProviderService.Local ? receipt.Catalogue :
                        new ProviderCapabilityCatalogue(service, ProviderCatalogueStatus.Unavailable, null, new(1), now, now.AddMinutes(1), [])).ToArray()));
    }

    private sealed class ThinkingRequestAdapter : IModelTurnAdapter
    {
        internal int Calls { get; private set; }
        internal byte[]? Wire { get; private set; }
        public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
            ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool, CancellationToken token)
        {
            var request = ModelToolProtocol.CreateRequest(provenance, profile, ModelToolProtocol.ReadContext(context.Span, provenance), [], 1);
            Wire = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(OllamaChatMessages.CreateRequest(request, profile!.Model.Value, []).Request);
            Calls++;
            return Task.FromResult(new ModelProviderReply(ModelTurnOutcome.Succeeded, provenance.Selection, new("Genuine visible answer", null)));
        }
    }

    [Fact]
    public async Task CollapsedPreparationRechecksNewPresentationAfterEarlierCompletionNotification()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."));
            await native.InitializeAsync();
            native.Main.LocalModelsEnabled = true;
            await native.Main.PreferenceUpdate;
            var preferences = new LocalProviderProfilePreferences(storage.Paths);
            preferences.Save(new(ProviderService.Local, []));
            var catalogue = new CountedInitialCatalogue(storage.Time) { Available = false };
            await using var composed = new Composition(storage, adapter: new AnswerAdapter(), localRequestCatalogue: catalogue);
            var model = composed.Model;
            model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."), feedbackModel: native.Main);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            var owner = new SessionsPresentationOwner(model, native.Main);
            var window = new ResponseWindow(native.Main);
            window.AttachSessions(model, owner);
            var represented = false;
            var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            model.PropertyChanged += (_, args) =>
            {
                if (!represented && args.PropertyName is nameof(SessionsViewModel.Status)
                    && model.ModelChipLabel is "Model unavailable")
                {
                    represented = true;
                    catalogue.Available = true;
                    window.Hide();
                    window.ShowSessions(expanded: false, activate: false);
                }
                if (represented && model.ModelChipLabel is "Choose a model") { ready.TrySetResult(); }
            };
            try
            {
                window.ShowSessions(expanded: false, activate: false);
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(10), storage.Token);
                await window.SessionView.ModelPreparationOperation.WaitAsync(storage.Token);

                represented.Should().BeTrue();
                window.IsExpanded.Should().BeFalse();
                (await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token)).Desired.Model
                    .Should().BeNull("reopening cannot choose the first available model");
                preferences.Load()!.For(ProviderService.Local).Should().BeNull();
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("passive-held")]
    [InlineData("models-off")]
    [InlineData("hidden-models-off")]
    public async Task InitialCollapsedComposerPreparesWithoutPickerExpansionOrForegroundInput(string initial)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."));
            await native.InitializeAsync();
            native.Main.LocalModelsEnabled = initial is not ("models-off" or "hidden-models-off");
            await native.Main.PreferenceUpdate;
            var preferences = new LocalProviderProfilePreferences(storage.Paths);
            preferences.Save(new(ProviderService.Local, []));
            var adapter = new AnswerAdapter();
            var catalogue = new CountedInitialCatalogue(storage.Time);
            await using var composed = new Composition(storage, adapter: adapter,
                localRequestCatalogue: catalogue);
            var model = composed.Model;
            model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."), feedbackModel: native.Main);
            if (initial is "passive-held") { await model.HoldPassiveObservationAsync(); }
            var owner = new SessionsPresentationOwner(model, native.Main);
            var window = new ResponseWindow(native.Main);
            window.AttachSessions(model, owner);
            try
            {
                using (var startup = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.HostSystem),
                    HostActivityLayer.Desktop, HostOperation.Startup))
                {
                    window.ShowSessions(expanded: false, activate: false);
                    startup.Complete(HostOperationOutcome.Completed);
                }
                await window.SessionView.AutomaticSelection.WaitAsync(storage.Token);
                Dispatcher.UIThread.RunJobs();
                if (initial is "passive-held")
                {
                    (await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token)).Revision.Should().Be(0);
                    model.ReleasePassiveObservation();
                    Dispatcher.UIThread.RunJobs();
                }
                if (initial is "models-off" or "hidden-models-off")
                {
                    await window.SessionView.ModelPreparationOperation.WaitAsync(storage.Token);
                    model.ModelChipLabel.Should().Be("Choose a model");
                    var observations = catalogue.Observations;
                    if (initial is "hidden-models-off") { window.Hide(); }
                    native.Main.LocalModelsEnabled = true;
                    await native.Main.PreferenceUpdate;
                    Dispatcher.UIThread.RunJobs();
                    if (initial is "hidden-models-off")
                    {
                        catalogue.Observations.Should().Be(observations, "hidden chats must not react by inspecting providers");
                        (await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token)).Revision.Should().Be(0);
                        window.ShowSessions(expanded: false, activate: false);
                    }
                }
                await window.SessionView.ModelPreparationOperation.WaitAsync(storage.Token);
                Dispatcher.UIThread.RunJobs();

                window.IsExpanded.Should().BeFalse();
                model.ModelChipLabel.Should().Be("Choose a model");
                model.ChatModelGroups.SelectMany(group => group.Rows).Should().Contain(row => row.Enabled && row.Model != null);
                (await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token)).Desired.Model
                    .Should().BeNull();
                preferences.Load()!.For(ProviderService.Local).Should().BeNull();
                adapter.Calls.Should().Be(0);
                var settledObservations = catalogue.Observations;
                Dispatcher.UIThread.RunJobs();
                catalogue.Observations.Should().Be(settledObservations, "unchanged eligibility must not duplicate preparation");
            }
            finally { owner.Revoke(); }
        });
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("pending-send")]
    [InlineData("saved")]
    [InlineData("unavailable")]
    [InlineData("no-models")]
    public async Task VisibleComposerKeepsTheStartingChoiceAndRequiresAnExplicitPickWhenMissing(string state)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."));
            await native.InitializeAsync();
            native.Main.LocalModelsEnabled = true;
            await native.Main.PreferenceUpdate;
            var preferences = new LocalProviderProfilePreferences(storage.Paths);
            preferences.Save(new(ProviderService.Local, state is "saved" or "unavailable"
                ? [new(ProviderService.Local, new("account"), new(1), new(state is "saved" ? "model-next" : "removed"),
                    new("effort"), new("window"))] : []));
            var before = preferences.Load()!.Serialize();
            var adapter = new AnswerAdapter();
            var paused = state is "pending-send" ? new PausedInitialCatalogue(storage.Time) : null;
            var catalogue = new SessionsProviderProfileTests.Catalogue(storage.Time);
            var target = (await catalogue.ObserveAsync(storage.Token)).For(ProviderService.Local).Models
                .Single(item => item.Id.Value is "model-next");
            await using var composed = new Composition(storage, adapter: adapter,
                localRequestCatalogue: state is "no-models" ? new UnavailableProviderCapabilityCatalogue(new Installed(), storage.Time)
                    : paused is not null ? paused : catalogue, localSelection: target.Selection);
            var model = composed.Model;
            model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."), feedbackModel: native.Main);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single());
            await model.ReadConversationAsync();
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 900, Height = 700 };
            try
            {
                model.ModelChipLabel.Should().Be("Model");
                window.Show();
                Dispatcher.UIThread.RunJobs();
                Task? pendingSend = null;
                if (paused is not null)
                {
                    await paused.Entered.Task.WaitAsync(storage.Token);
                    model.ComposerBody = "Use this session's selected model";
                    pendingSend = model.SubmitConversationAsync(PromptSubmissionMode.Queue);
                    pendingSend.IsCompleted.Should().BeFalse();
                    adapter.Calls.Should().Be(0);
                    model.ConversationMessages.Should().BeEmpty();
                    paused.Release.TrySetResult();
                }
                await view.ModelPreparationOperation;
                Dispatcher.UIThread.RunJobs();

                var choice = await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token);
                preferences.Load()!.Serialize().Should().Be(before);
                if (pendingSend is null)
                {
                    adapter.Calls.Should().Be(0);
                    model.ConversationMessages.Should().BeEmpty();
                }
                if (state is not ("missing" or "pending-send"))
                {
                    choice.Revision.Should().Be(0);
                    model.ModelChipLabel.Should().Be(state is "saved"
                        ? "On-device · Synthetic next model · Synthetic effort" : "Model unavailable");
                    if (state is "unavailable") { model.ModelChipDescription.Should().Contain("no longer offers"); }
                    if (state is "no-models") { model.ModelChipDescription.Should().Contain("no on-device model is ready"); }
                    return;
                }
                if (pendingSend is not null)
                {
                    await pendingSend;
                    model.ComposerBody.Should().Be("Use this session's selected model");
                }
                model.ModelChipLabel.Should().Be("Choose a model");
                choice.Desired.Model.Should().BeNull();
                adapter.Calls.Should().Be(0);
                model.ConversationMessages.Should().BeEmpty();
                await model.OpenChatModelsAsync();
                await model.ApplyChatModelAsync(model.ChatModelGroups.Single(group => group.Service == ProviderService.Local)
                    .Rows.Single(row => row.Model?.Id.Value is "model-next"));
                model.IsChatModelDetailOpen.Should().BeTrue();
                model.CanApplyChatDetail.Should().BeFalse("neither option has a single advertised default");
                model.ChatDetailReasoning = model.ChatDetailReasonings.Single(option => option.Id.Value is "effort");
                model.ChatDetailContext = model.ChatDetailContexts.Single(option => option.Id.Value is "window");
                await model.ApplyChatDetailAsync();
                model.ModelChipLabel.Should().Be("On-device · Synthetic next model · Synthetic effort");
                model.ModelChipDescription.Should().Contain("set for this session");
                model.ComposerBody = "Use this session's selected model";
                await model.SubmitConversationAsync(PromptSubmissionMode.Queue);

                adapter.Calls.Should().Be(1, model.Status);
                adapter.Profile!.Model.Should().Be(new ProviderChoiceId("model-next"));
                model.ConversationMessages.Should().ContainSingle().Which.HasAssistantResponse.Should().BeTrue();
                preferences.Load()!.Serialize().Should().Be(before);
            }
            finally { paused?.Release.TrySetResult(); window.Close(); }
        });
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("privacy")]
    [InlineData("session")]
    [InlineData("source")]
    public async Task ModelPreparationRejectsRetiredPresentationWithoutChangingTheOriginalSession(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var storage = new InteractionStorageFixture();
            await storage.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(storage);
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."));
            await native.InitializeAsync();
            native.Main.LocalModelsEnabled = true;
            await native.Main.PreferenceUpdate;
            var preferences = new LocalProviderProfilePreferences(storage.Paths);
            preferences.Save(new(ProviderService.Local, []));
            var catalogue = new PausedInitialCatalogue(storage.Time);
            var adapter = new AnswerAdapter();
            await using var composed = new Composition(storage, adapter: adapter, localRequestCatalogue: catalogue);
            var model = composed.Model;
            model.BindChatCommands(_ => false, _ => throw new InvalidOperationException("No command is expected."), feedbackModel: native.Main);
            var other = await composed.Workspace.CreateAsync(new("Other session"), RequestOrigin.LocalUi, storage.Token);
            await model.RefreshAsync();
            await model.SelectAsync(model.Sessions.Single(entry => entry.Authority.SessionId == storage.Request.SessionId));
            await model.ReadConversationAsync();
            var view = new SessionInteractionView { DataContext = model };
            var window = new Window { Content = view, Width = 900, Height = 700 };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                var preparing = view.ModelPreparationOperation;
                await catalogue.Entered.Task.WaitAsync(storage.Token);
                window.IsVisible.Should().BeTrue();
                model.ModelChipLabel.Should().Be("Checking models");
                model.ModelChipDescription.Should().Contain("Checking");
                model.ChatModelGroups.Should().BeEmpty();
                model.CanCompose.Should().BeTrue("model discovery must not block the composer");
                model.ComposerBody = "Kept while checking models";
                model.ComposerBody.Should().Be("Kept while checking models");
                if (boundary is "hide") { window.Hide(); }
                if (boundary is "privacy") { composed.Access.CanInspect = false; }
                if (boundary is "session")
                { await model.SelectAsync(model.Sessions.Single(entry => entry.Authority == other.Authority)); }
                if (boundary is "source") { view.DataContext = null; }
                catalogue.Release.TrySetResult();
                await preparing;

                (await storage.Store.ReadProviderProfile(storage.Request.SessionId, storage.Token)).Revision.Should().Be(0);
                preferences.Load()!.For(ProviderService.Local).Should().BeNull();
                adapter.Calls.Should().Be(0);
            }
            finally { catalogue.Release.TrySetResult(); window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CompactShieldKeepsTheSamePermissionTabAcrossDelayedExpansion(bool deactivate) =>
        HeadlessSession.RunAsync(async () =>
        {
            await using var native = new NativeUxFixtureSession(Path.GetFullPath("."), exactGrants: true);
            await using var admission = new AudioControlAdmission(native.Interactions, native.Interactions, new(native.Tasks));
            var catalogue = new PausedInitialCatalogue(native.Time) { Hold = false };
            var preferences = new LocalProviderProfilePreferences(native);
            var app = new ProviderProfileConfigurationService(preferences, catalogue, admission, native.Audit, native.Time);
            await native.InitializeAsync(null, providerProfileConfiguration: app);
            var profiles = new SessionProviderProfileConfigurationService(native.Sessions, native.Interactions, preferences,
                catalogue, native.Time, NullLogger<SessionProviderProfileConfigurationService>.Instance, app);
            await using var conversation = new SessionConversationService(native.Interactions, native.Interactions, native.Sessions,
                native.Access, new NoResponseModeModelAdmission(), native.Time, NullLogger<SessionConversationService>.Instance);
            using var responses = new ResponseWindowController(native.Main, NullLogger<ResponseWindowController>.Instance);
            await using var sessions = new SessionsWindowController(native.Main, native.Sessions, native.Evidence, native.Access,
                NullLogger<SessionsViewModel>.Instance, providers: profiles, conversation: conversation);
            sessions.CreateInteraction = responses.PrepareSessions;
            sessions.Bind();
            using var grants = new ExactGrantsWindowController(native.Main, native.Interactions, native.ExactGrantControl!,
                native.Access, () => native.Access.Open, NullLogger<ExactGrantsViewModel>.Instance,
                new PermissionGrantManagementService(native.Interactions));
            grants.BindWorkbench(responses.PrepareWorkbenchOwner, view => responses.ShowHostedView(WorkbenchActivity.Permissions, view));
            sessions.OpenPermissionGrants = (target, name, current) => grants.Open(target, current, name);
            sessions.SynchronizePermissionGrants = grants.SynchronizeSessionAdmission;
            sessions.ShowStartupWorkspace(expanded: true, static () => true);
            var window = responses.PrepareWorkbenchOwner();
            var chat = window.SessionView;
            var model = (SessionsViewModel)chat.DataContext!;
            window.Width = 900;
            window.Activate();
            await model.SelectExactAsync(native.ExactLifecycleSession, static () => true, native.Token);
            await model.ReadConversationAsync();
            await chat.ModelPreparationOperation.WaitAsync(native.Token);
            model.ComposerBody = "Keep this unsent";

            void Press(Button button)
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame();
                button.IsEffectivelyEnabled.Should().BeTrue(model.Status);
                var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseMove(point);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }

            window.FindControl<Button>("CollapseWorkbench")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            await chat.ModelPreparationOperation.WaitAsync(native.Token);
            window.IsExpanded.Should().BeFalse();
            var original = model.SelectedSessionRecord!;
            original.Authority.SessionId.Should().Be(native.ExactLifecycleSession);
            var selection = model.CaptureDraftPresentationEligibility();
            var shield = chat.FindControl<Button>("ConversationPermissions")!;
            var tabs = chat.FindControl<TabControl>("DocumentTabs")!;
            var content = chat.FindControl<ContentControl>("DetailsContent")!;
            catalogue.Hold = true;
            try
            {
                Press(shield);
                if (deactivate) { HeadlessSession.SetActivation(window, false); }
                await chat.Operation.WaitAsync(native.Token);
                await grants.InventoryOperation.WaitAsync(native.Token);
                window.IsExpanded.Should().BeTrue(model.Status);
                var scoped = content.Content.Should().BeOfType<ExactGrantsView>("the shield must mount before preparation finishes").Which;
                scoped.IsNativePresented.Should().BeTrue();
                tabs.ItemCount.Should().Be(1);
                var preparing = chat.ModelPreparationOperation;
                await Task.WhenAny(catalogue.Entered.Task, preparing).WaitAsync(native.Token);
                catalogue.Entered.Task.IsCompletedSuccessfully.Should().BeTrue("expanding Chat must exercise provider preparation");
                preparing.IsCompleted.Should().BeFalse();
                // Win32 can finish the narrow-to-wide transition after the permission view is mounted.
                window.Width = 1705;
                window.UpdateLayout();
                Dispatcher.UIThread.RunJobs();
                chat.FindControl<GridSplitter>("DetailsDivider")!.IsEffectivelyVisible.Should().BeTrue();
                selection().Should().BeTrue("the controller handoff and resize must preserve the session before releasing preparation");
                content.Content.Should().BeSameAs(scoped);
                window.IsActive.Should().Be(!deactivate);
                catalogue.Release.TrySetResult();
                await preparing.WaitAsync(native.Token);
                Dispatcher.UIThread.RunJobs();
                await model.ListReloadOperation.WaitAsync(native.Token);
                await chat.AutomaticSelection.WaitAsync(native.Token);
                await chat.ModelPreparationOperation.WaitAsync(native.Token);
                Dispatcher.UIThread.RunJobs();
                selection().Should().BeTrue("a cancelled model check must not clear and reselect the same session");
                model.SelectedSessionRecord.Should().Be(original);
                model.ComposerBody.Should().Be("Keep this unsent");
                shield.IsEffectivelyVisible.Should().BeTrue();
                shield.IsEffectivelyEnabled.Should().BeTrue();
                content.Content.Should().BeSameAs(scoped);
                scoped.IsNativePresented.Should().BeTrue();
                tabs.IsEffectivelyVisible.Should().BeTrue();
                tabs.ItemCount.Should().Be(1);
                tabs.SelectedIndex.Should().Be(0);
            }
            finally { catalogue.Release.TrySetResult(); }
        });

    private sealed class PausedInitialCatalogue(TimeProvider time) : IProviderCapabilityCatalogue
    {
        internal bool Hold { get; set; } = true;
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
        {
            if (Hold)
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return await new SessionsProviderProfileTests.Catalogue(time).ObserveAsync(cancellationToken);
        }
    }

    private sealed class CountedInitialCatalogue(TimeProvider time) : IProviderCapabilityCatalogue
    {
        internal int Observations { get; private set; }
        internal bool Available { get; set; } = true;
        public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
        {
            Observations++;
            var current = await new SessionsProviderProfileTests.Catalogue(time).ObserveAsync(cancellationToken);
            return Available ? current : new(current.Installation, current.Catalogues.Select(catalogue =>
                catalogue.Service != ProviderService.Local ? catalogue
                    : new ProviderCapabilityCatalogue(ProviderService.Local, ProviderCatalogueStatus.Unavailable, null,
                        catalogue.Revision, catalogue.ObservedAt, catalogue.ValidUntil, [])).ToArray());
        }
    }
}
