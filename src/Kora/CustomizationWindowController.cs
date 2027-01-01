using System.ComponentModel;
using System.Text;

using Avalonia.Controls;
using Avalonia.Threading;

using Kora.Application.Definitions;
using Kora.Application.ViewModels;
using Kora.Core.Artifacts;
using Kora.Core.Customizations;
using Kora.Core.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Commands;

using Microsoft.Extensions.Logging;

namespace Kora;

internal sealed partial class CustomizationWindowController(
    MainViewModel main, CustomizationManagementService management, ICustomizationAuthoring authoring,
    ArtifactCatalogue catalogue, ArtifactCatalogueReloadService reload,
    Func<bool> ownsHost, Func<long> ownershipRevision, ILogger<CustomizationWindowController> logger,
    Func<string, string, RequestOrigin, Func<bool>, Task>? addOwnedAgent = null,
    Kora.Application.Configuration.McpServerConfigurationService? mcpConfiguration = null,
    Kora.Application.Configuration.ArtifactDirectoryConfigurationService? mcpSettings = null,
    Kora.Application.Hosting.SessionConversationService? mcpConversation = null,
    Func<CopilotCustomizationWorkflow>? copilotWorkflow = null,
    Func<HostedCustomizationWorkflow>? claudeWorkflow = null,
    OwnedInstructionEditorActions? ownedInstructions = null,
    OwnedInstructionEditorActions? ownedPrompts = null,
    Kora.Application.Voice.ComposerDictationService? dictation = null,
    TimeProvider? restoreTime = null,
    LocationFolderPicker.Pick? locationFolderPicker = null) : IDisposable
{
    private CustomizationView? window;
    private CustomizationWindow? adapter;
    private Func<Window>? getWorkbench;
    private Action<CustomizationView>? presentWorkbench;
    private CancellationTokenSource? lifetime;
    private IReadOnlyList<CustomizationSource> sources = [];
    private bool sourcesLoaded;
    private readonly Dictionary<string, CustomizationSnapshot> bundled = new(StringComparer.Ordinal);
    private CustomizationSource? source;
    private CustomizationSource? registeredOriginal;
    private CustomizationSnapshot? baseline;
    private CustomizationSource? deletionRecoverySource;
    private DeclarativeSkillAdaptation? skillAdaptation;
    private IReadOnlyList<Kora.Core.Artifacts.ArtifactDefinition>? adaptationCatalogue;
    private long adaptationReloadFailure;
    private bool adaptationUnconfirmed;
    private List<CustomizationFile> draft = [];
    private string? selectedFile;
    private bool changingBuffer;
    private bool busy;
    private bool closing;
    private bool disposed;
    private long ownerRevision;
    private long draftRevision;
    private Task active = Task.CompletedTask;
    private CustomizationCommand? pendingCommand;
    private CustomizationVoiceTarget? voiceTarget;
    private CustomizationVoiceRequest? voiceRequest;
    private bool voiceHandoff;
    private CancellationTokenSource? promptAuthoringLifetime;
    private Func<bool>? promptAuthoringConfiguration;
    private Func<bool>? promptAuthoringInput;
    private long promptAuthoringRevision;
    private (CustomizationSource Source, bool Enabled)? pendingUse;
    private string? listedLocations;
    internal CustomizationVoiceTarget? VoiceTarget => voiceTarget;

    internal void BindWorkbench(Func<Window> owner, Action<CustomizationView> present)
    {
        getWorkbench = owner;
        presentWorkbench = present;
    }

    internal async Task WaitForOperation()
    {
#pragma warning disable VSTHRD003 // Observes only the operation owned by this controller; no replacement is started.
        await active;
        await liveObserved;
#pragma warning restore VSTHRD003
    }

    internal async Task<bool> ShowRegisteredMcpAsync(bool lookupWorkIq, Func<bool> admitted)
    {
        if (!admitted() || busy || window?.LocationEditor is not null)
        { throw new InvalidOperationException("Registered MCP navigation requires the original idle host presentation."); }
        Open();
        if (window is not { } opened)
        { throw new InvalidOperationException("The registered MCP view could not be presented."); }
        await WaitForOperation();
        if (!admitted() || !ReferenceEquals(window, opened) || !Eligible())
        { throw new OperationCanceledException("Registered MCP navigation was retired before metadata presentation."); }
        var read = ReadRegisteredMcpMetadataAsync(opened, admitted);
        active = read;
        if (!await read) { return false; }
        opened.Kind = CustomizationKind.McpServer;
        RenderSources();
        var registered = sources.Where(item => item.Kind == CustomizationKind.McpServer).ToArray();
        var unavailable = registered.Count(item => item.UnavailableReason is not null);
        if (lookupWorkIq)
        {
            var matches = registered.Where(item => WorkspaceSurfaceCommand.MatchesObservationName(item.Name, "WorkIQ")).ToArray();
            opened.Search.Text = "WorkIQ";
            opened.Status.Text = matches.Length == 0
                ? unavailable == 0
                    ? $"No MCP server named WorkIQ was found in {AssistantNameDisplay.Current.Name}'s registered metadata. Scope: registered sources only, not an internet search. Broader discovery requires separate source/network consent. No connection or model call was made."
                    : "WorkIQ lookup unconfirmed: registered MCP source metadata is unavailable. No absence or complete inventory is claimed. Use the Manage configuration files cog beside User to check additional files, then explicitly retry. No connection or model call was made."
                : $"Found {matches.Length} registered MCP source(s) named WorkIQ. Scope: {AssistantNameDisplay.Current.Name}'s registered metadata only. Presence in this list does not establish connector readiness, authentication or permission. No connection or model call was made.";
            if (unavailable != 0) { opened.Status.Text += $" Unavailable registered entries: {unavailable}. The inventory is incomplete."; }
            return matches.Length != 0 || unavailable == 0;
        }
        else
        {
            opened.Search.Text = string.Empty;
            opened.Status.Text = $"Registered MCP metadata: {registered.Length} observed entries; {unavailable} unavailable sources. "
                + (unavailable == 0 ? string.Empty : "Incomplete inventory; no empty success or absence is claimed. ")
                + "Disabled entries remain visible. No endpoints, launch arguments or credentials were disclosed; no network, model or tool invocation occurred.";
            return unavailable == 0;
        }
    }

    private async Task<bool> ReadRegisteredMcpMetadataAsync(CustomizationView opened, Func<bool> admitted)
    {
        var token = lifetime?.Token ?? throw new InvalidOperationException("The registered MCP source owner is unavailable.");
        bool Current() => admitted() && ReferenceEquals(window, opened) && Eligible();
        SupersedeObservation();
        busy = true;
        try
        {
            sources = [];
            sourcesLoaded = false;
            opened.ShowSourceListMessage("Loading customizations...");
            Interlocked.Increment(ref capabilityPresentationRevision);
            ClearCapabilityMetadata();
            opened.Status.Text = "Reading current registered MCP metadata. The previous lookup result has been retired.";
            var disk = await management.List(Current, token);
            RequireCurrent(Current, token);
            sources = [.. bundled.Values.Select(snapshot => snapshot.Source), .. disk];
            RefreshCapabilityMetadata();
            sourcesLoaded = true;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException or OperationCanceledException)
        {
            CustomizationFailed(logger, exception.GetType().Name);
            if (ReferenceEquals(window, opened))
            {
                ShowListFailure(opened);
                opened.Status.Text = "Registered MCP metadata unavailable or retired. No complete inventory, absence or previous found result is claimed; explicitly retry after inspecting the source.";
            }
            return false;
        }
        finally { busy = false; ScheduleLiveInventory(); }
    }

    internal void Bind()
    {
        main.CustomizationRequested += Route;
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.PropertyChanged += OnMainChanged;
        management.UseChanged += OnUseChanged;
        catalogue.Changed += OnUseChanged;
        reload.DiskReloaded += OnDiskReloaded;
        if (mcpConfiguration is not null) { mcpConfiguration.Changed += OnMcpMetadataChanged; }
        if (mcpSettings is not null) { mcpSettings.Changed += RetireCapabilityMetadata; mcpSettings.Changed += OnLocationsChanged; }
        main.BindCustomizationShutdown(PrepareClose);
        main.BindCustomizationVoice(RouteVoice);
    }

    private bool Eligible() => !disposed && window is { IsNativePresented: true } && ownsHost()
        && ownerRevision == ownershipRevision() && main.CanRevealPrivatePresentation
        && main.CaptureInstructionEditorEligibility()();

    internal void Open()
    {
        if (disposed) { return; }
        if (!ownsHost() || !main.CaptureInstructionEditorEligibility()())
        { main.ReportPrivateWindowUnavailable("Customizations", ownsHost()); return; }
        if (window is not null)
        {
            if (!ownsHost() || ownerRevision != ownershipRevision() || !main.CaptureInstructionEditorEligibility()())
            { OnPrivacyClosed(this, EventArgs.Empty); return; }
            if (presentWorkbench is not null) { presentWorkbench(window); }
            else { adapter!.Show(); }
            window.Owner.Activate();
            ScheduleLiveInventory();
            PublishVoiceTarget();
            return;
        }
        ownerRevision = ownershipRevision();
        lifetime = new();
        if (getWorkbench is not null)
        { window = new CustomizationView(Start, main, getWorkbench()); }
        else
        {
            adapter = new CustomizationWindow(Start, main);
            window = adapter.View;
        }
        window.Files.SelectionChanged += (_, _) => SelectFile();
        window.CanOpenLocations = () => !busy && !closing && Eligible();
        window.LocationEditorClosed += PublishVoiceTarget;
        window.LocationRequested += () => Start("Locations");
        window.LocationKindChanged += () =>
        {
            if (!main.CanChangeArtifactDirectories) { return; }
            liveInventoryPending = true;
            ScheduleLiveInventory();
        };
        BindEditorTools(window);
        window.Editor.PropertyChanged += (_, change) =>
        {
            if (change.Property == TextBox.TextProperty && !changingBuffer) { InputChanged(); }
        };
        window.Request.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { InputChanged(); } };
        window.CopilotTarget.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { InputChanged(); } };
        window.RequiredPromptInputs.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { InputChanged(); } };
        window.NewName.PropertyChanged += (_, change) =>
        { if (change.Property == TextBox.TextProperty) { InputChanged(); } };
        window.InstructionFoldersRequested += () => Start("Instruction folders");
        window.InstructionFolders.SelectionChanged += (_, _) => InputChanged();
        window.Kinds.SelectionChanged += (_, _) => InputChanged();
        window.PresentationLost += () =>
        {
            RetireVoiceTarget(); RetirePromptAuthoring(); selectedCancellation?.Cancel();
            if (window?.IsNativePresented != true) { CancelMcpAccess(); }
        };
        window.Activated += (_, _) => { ScheduleLiveInventory(); PublishVoiceTarget(); };
        // Activated can precede IsActive; also observe the committed foreground state.
        window.Closing += OnClosing;
        window.Closed += (_, _) => ClearWindow();
        if (presentWorkbench is not null) { presentWorkbench(window); }
        else { adapter!.Show(); }
        Start("Refresh");
    }

    internal Action? OpenKnowledgeSources { get; set; }
    internal Action? OpenSharedSkillSources { get; set; }
    internal Action<CustomizationSource>? OpenSavedPermissions { get; set; }
    internal Action<string, Kora.Core.Mcp.McpCapability>? OpenCapabilityPermissions { get; set; }

    // Knowledge sources is a Customizations type: its manager is shown in this page, not a separate review.
    internal bool ShowKnowledgeSources(Control view)
    {
        Open();
        if (window is not { } opened) { return false; }
        opened.ShowKnowledgeSources(view);
        return true;
    }

    internal void ClearKnowledgeSources(Control view) => window?.ClearKnowledgeSources(view);

    private void Start(string action)
    {
        if (window?.LocationEditor is not null && action is not "Locations") { return; }
        if (action is "Knowledge sources")
        {
            try { (OpenKnowledgeSources ?? throw new InvalidOperationException(action + " is not available."))(); }
            catch (InvalidOperationException)
            {
                // The Knowledge sources tab hides the status line, so its reason is reported like other private windows.
                main.ReportPrivateWindowUnavailable("Knowledge sources", ownsHost());
            }
            return;
        }
        if (action is "Stop selected Copilot request" or "Stop selected Claude request") { StopSelected(); return; }
        if (action is "Run built-in skill" or "Run built-in skill again") { RunBuiltInSkill(action is "Run built-in skill again"); return; }
        if (action is "Shared skill sources")
        {
            if (OpenSharedSkillSources is { } open) { open(); }
            else { window?.Status.Text = "Shared profile skills are not available in this window because their presenter is missing. No safe use is available here."; }
            return;
        }
        if (action is "Mcp input") { if (!changingBuffer) { InputChanged(); } return; }
        RetireVoiceTarget();
        if (action is "Cancel prompt authoring")
        { RetirePromptAuthoring(); window?.Status.Text = "Prompt authoring cancelled. Your draft is kept. Model resources stay owned until they finish stopping."; return; }
        if (action is "Filter" or "Select") { RetirePromptAuthoring(); }
        if (action is "Filter") { RenderSources(); ShowRenameRecovery(); PublishVoiceTarget(); return; }
        if (busy || disposed)
        {
            if (busy && action is "Select") { InputChanged(); }
            // A refused switch change shows the saved state again.
            if (action is "Use") { RenderSources(); }
            window?.Status.Text = "Wait for the current operation or cancel its review."; return;
        }
        active = Run(action);
    }

    private async Task Run(string action)
    {
        if (window is not { } opened || lifetime is null) { return; }
        SupersedeObservation();
        busy = true;
        var token = lifetime.Token;
        var call = main.CallPolicyRevision;
        Func<bool> originalInput = action switch
        {
            "Voice" => () => voiceRequest?.IsAdmitted == true,
            "Command" => pendingCommand!.IsCurrent,
            _ => main.CaptureInstructionEditorEligibility(),
        };
        bool Current() => ReferenceEquals(window, opened) && Eligible() && originalInput() && main.CallPolicyRevision == call;
        if (action is "Refresh") { sourcesLoaded = false; }
        try
        {
            if (!Current()) { throw new InvalidOperationException("Customization privacy, host or call admission changed."); }
            using var activity = HostActivity.BeginOperation(HostActivityLayer.Desktop, HostOperation.Request, HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi);
            if (action is "Command" && pendingCommand?.Operation is "Refine" && activity.Request.Origin == RequestOrigin.ActivatedVoice)
            {
                originalInput = pendingCommand.ReviewContinuation
                    ?? throw new InvalidOperationException("The original activated authoring authority is unavailable.");
            }
            if (action is "Command" && activity.Request.Origin == RequestOrigin.ActivatedVoice && IsSpokenWriteReview())
            {
                originalInput = pendingCommand!.ReviewContinuation
                    ?? throw new InvalidOperationException("The original activated review authority is unavailable.");
                spokenReviewLifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
                spokenReviewLifetime.CancelAfter(TimeSpan.FromMinutes(2));
                token = spokenReviewLifetime.Token;
            }
            switch (action)
            {
                case "Voice": await VoiceCore(Current, token); break;
                case "Command": await RouteCore(pendingCommand!, Current, token); break;
                case "Refresh": await Refresh(Current, token); break;
                case "Locations": await ManageLocations(opened, Current, token); break;
                case "Run selected with Copilot": await RunSelectedCopilot(Current, token); break;
                case "Run selected with Claude": await RunSelectedClaude(Current, token); break;
                case "Mcp capabilities": await ManageCapabilities(Current, token); break;
                case "Saved permissions":
                    if (OpenSavedPermissions is not { } open || source is null || !ReferenceEquals(source, opened.ShownSource)
                        || !sources.Contains(source))
                    { opened.Status.Text = "Select a saved item to see its permissions."; break; }
                    open(source);
                    break;
                case "Capability permissions":
                    if (OpenCapabilityPermissions is not { } show || opened.SelectedCapability is not { } row
                        || !displayedServers.TryGetValue(row.ServerId, out var server)
                        || !server.View.Items.Contains(row.Capability))
                    { opened.Status.Text = "Select a current capability to see its permissions."; break; }
                    show(row.ServerId, row.Capability);
                    break;
                case "Select":
                    if (opened.SelectedSource is { } selected && await LeaveDraft(Current, token)) { await Inspect(selected, false, Current, token); }
                    break;
                case "Instruction folders":
                    var folders = await management.ListInstructionDestinations(Current, token);
                    RequireCurrent(Current, token);
                    opened.ShowInstructionFolders(folders);
                    break;
                case "Create" when opened.ChoosingInstructionFolder:
                    var revision = draftRevision;
                    bool SamePrompt() => Current() && draftRevision == revision;
                    if (await LeaveDraft(SamePrompt, token) && SamePrompt())
                    { await Create(CustomizationScope.User, SamePrompt, token); }
                    break;
                case "Create":
                    if (await LeaveDraft(Current, token)) { await Create(opened.Scope, Current, token); }
                    break;
                case "Create Kora adaptation": case "Save as copy": await Copy(Current, token); break;
                case "Review original registration": await RegisterOriginal(Current, token); break;
                case "Withdraw original registration": await WithdrawOriginal(Current, token); break;
                case "Compare external": await CompareOriginal(Current, token); break;
                case "Save": await Save(Current, token); break;
                case "Delete": await Delete(Current, token); break;
                case "Rename": await RenameOwned(recover: false, Current, token); break;
                case "Finish rename": await RenameOwned(recover: true, Current, token); break;
                case "Restore previous version": await RestorePrevious(Current, token); break;
                case "Check for problems": await CheckOwned(compare: false, Current, token); break;
                case "Compare with saved": await CheckOwned(compare: true, Current, token); break;
                case "Update from saved file": await UpdateFromSaved(Current, token); break;
                case "Open built-in skill":
                    if (pendingBuiltInSkill is { } builtIn && await LeaveDraft(Current, token)) { await Inspect(builtIn, false, Current, token); }
                    break;
                case "Reload":
                    if (source is not null && await LeaveDraft(Current, token)) { await Inspect(source, false, Current, token); }
                    break;
                case "Review recovery":
                    if (source is not null && await LeaveDraft(Current, token)) { await Inspect(source, true, Current, token); }
                    else if (opened.SelectedSource is { } recovery && await LeaveDraft(Current, token)) { await Inspect(recovery, true, Current, token); }
                    break;
                case "Use": await SetUse(Current, token); break;
                case "Refine": await Refine(Current, token); break;
                case "Add file": case "Rename file": case "Remove file": EditComponent(action); break;
            }
            activity.Complete(Kora.Core.Diagnostics.HostOperationOutcome.Completed);
        }
        catch (OperationCanceledException)
        {
            if (ReferenceEquals(window, opened) && action is "Locations")
            { opened.LocationEditor?.Fail("The check was interrupted. Check the saved list before making another change."); }
            else if (ReferenceEquals(window, opened) && action is not "Refresh")
            { opened.Status.Text = "Operation cancelled. Inspect any attempted save before another operation; recovery may be needed."; }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or ArgumentException or NotSupportedException
            || action is "Locations" && exception is System.Runtime.InteropServices.COMException)
        {
            CustomizationFailed(logger, exception.GetType().Name);
            if (action is "Locations" && ReferenceEquals(window, opened))
            { ReportLocationFailure(opened, exception); }
            else if (action is "Refresh")
            {
                if (ReferenceEquals(window, opened)) { sourcesLoaded = false; ClearCapabilityMetadata(); }
            }
            else if (ReferenceEquals(window, opened) && opened.ChoosingInstructionFolder && action is "Instruction folders" or "Create")
            {
                opened.ShowInstructionFolderMessage(action is "Instruction folders"
                    ? "Kora couldn't check your instruction folders. Use the Manage folders cog beside User, then choose Refresh."
                    : "Kora couldn't prepare this instruction. Use the Manage folders cog beside User to check the folder and choose a name that isn't already used.");
            }
            else if (ReferenceEquals(window, opened) && action is "Review original registration")
            {
                opened.Status.Text = "Kora couldn't open this original. Select a current local .instructions.md file in a User instruction folder. Only native kora-format: 1 files with a lowercase file name up to 64 characters can be edited or deleted.";
            }
            else if (ReferenceEquals(window, opened) && action is "Save" && NewUserInstruction)
            {
                opened.Status.Text = "Your draft is kept. Check the selected folder and file before saving again. Kora couldn't confirm the save and won't replace an existing file or choose another folder.";
            }
            else if (ReferenceEquals(window, opened)) { opened.Status.Text = "The customization operation did not finish. Its result may be uncertain. Inspect the current item and any destination before a fresh review; no completion or undo is confirmed."; }
            else { main.ReportHostInteractionFailure("The customization operation did not finish. Its result may be uncertain. Inspect the item and any destination before a fresh review; no completion or undo is confirmed."); }
        }
        finally
        {
            if (!sourcesLoaded && ReferenceEquals(window, opened)) { ShowListFailure(opened); }
            spokenReviewLifetime?.Dispose();
            spokenReviewLifetime = null;
            writeAnswer = null;
            busy = false; voiceRequest = null; PublishVoiceTarget(); ScheduleLiveInventory();
        }
    }

    private void InputChanged()
    {
        draftRevision++;
        window?.ValidationStatus.Text = string.Empty;
        selectedCancellation?.Cancel();
        CancelMcpAccess();
        RetirePromptAuthoring();
        if (!voiceHandoff) { RetireVoiceTarget(); }
        window?.CancelReview();
        if (!voiceHandoff) { PublishVoiceTarget(); }
    }

    private void RetireVoiceTarget()
    {
        voiceTarget?.Retire();
        voiceTarget = null;
        main.PublishCustomizationVoiceTarget(null);
        window?.SetVoiceCaptureAvailable(false);
        if (voiceRequest is not null) { window?.CancelReview(); }
        if (window is { } opened) { opened.VoiceContext.Text = "Voice context unavailable. Focus one current artifact and activate again."; }
    }

    private void PublishVoiceTarget()
    {
        if (busy || window is not { IsActive: true, IsNativePresented: true, LocationEditor: null } opened || source is null || !Eligible()
            || ReferenceEquals(source, staleSelection) || source.Kind == CustomizationKind.McpServer) { return; }
        if (voiceTarget is { IsCurrent: true }) { return; }
        var input = main.CaptureCustomizationVoiceEligibility();
        var owner = ownerRevision;
        var target = new CustomizationVoiceTarget(new(source.Kind, source.Scope, source.Name, selectedFile,
            source.IsReadOnly, baseline?.RecoveryDetails is not null),
            () => input() && ownsHost() && owner == ownershipRevision());
        voiceTarget = target;
        main.PublishCustomizationVoiceTarget(target);
        opened.SetVoiceCaptureAvailable(!source.IsReadOnly && baseline?.RecoveryDetails is null);
        opened.VoiceContext.Text = "Voice context: " + source.Kind + " / " + source.Scope + " / " + source.Name
            + "\n" + source.Location + "\nActivate voice to request a proposal; this never saves or enables it.";
    }

    internal async Task RouteVoice(CustomizationVoiceRequest request)
    {
        if (busy || !ReferenceEquals(request.Target, voiceTarget) || !request.IsCurrent)
        { main.ReportHostInteractionFailure("The original editor voice target is no longer current. No session received this input."); return; }
        voiceRequest = request;
        active = Run("Voice");
#pragma warning disable VSTHRD003 // Join this controller's exact voice operation, including delayed inference release.
        await active;
#pragma warning restore VSTHRD003
    }

    private async Task VoiceCore(Func<bool> current, CancellationToken token)
    {
        var request = voiceRequest!;
        bool Exact() => current() && (request.IsCurrent || request.IsAuthoringDecisionCurrent);
        RequireCurrent(Exact, token);
        RequireOptionalItem();
        if (source is null || source.IsReadOnly || baseline?.RecoveryDetails is not null)
        { throw new InvalidOperationException("Voice authoring needs an editable artifact without pending recovery. Built-ins require an explicitly chosen Kora copy."); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        token = deadline.Token;
        var metadata = System.Text.Json.JsonSerializer.Serialize(request.Target.Context);
        var routingAnswer = await ReviewAuthoring("Review editor voice routing disclosure",
            "LOCAL ROUTING ONLY. Send exactly this recognized request and editor metadata to the local model."
            + "\nNo draft files, session conversations, tools or save authority are supplied.\n\nREQUEST\n" + request.Text + "\n\nMETADATA\n" + metadata,
            "Interpret editor intent: send your recognized request and editor metadata to the local model on this device. "
                + "No draft files, conversations, tools or save are supplied.",
            "Interpret editor intent", Exact, token);
        if (routingAnswer is null) { return; }
        RequireCurrent(Exact, token);
        CustomizationVoiceIntent intent;
        using (var continuation = routingAnswer.ContinueRead())
        {
            intent = await authoring.Interpret(request.Target.Context, request.Text, Exact, token);
            continuation.Complete(HostOperationOutcome.Completed);
        }
        RequireCurrent(Exact, token);
        if (intent is CustomizationVoiceIntent.Clarify)
        {
            var originalSource = source;
            var originalBaseline = baseline;
            var revision = draftRevision;
            bool QuestionCurrent() => current() && request.IsAdmitted && ReferenceEquals(source, originalSource)
                && ReferenceEquals(baseline, originalBaseline) && draftRevision == revision;
            await using var question = main.CreateCustomizationClarification(request, QuestionCurrent, logger, token);
            CustomizationVoiceChoice choice;
            try
            {
                choice = await window!.ReviewClarification(
                "Did you mean this artifact?\n" + source.Kind + " / " + source.Scope + " / " + source.Name
                + "\n" + source.Location
                + "\n\nREQUEST\n" + request.Text
                + "\n\nChoose only an artifact refinement or discussion. Nothing has been sent to another session."
                + "\nFor another artifact, a session, a New request, literal dictation or mixed destinations, cancel and explicitly address the intended target.",
                question, token);
            }
            finally { main.ReleaseCustomizationClarification(question); }
            if (choice is CustomizationVoiceChoice.Cancel)
            { if (window is { } presented) { presented.Status.Text = question.Status; } return; }
            RequireCurrent(Exact, token);
            await management.RequireUnchangedSource(originalSource, originalBaseline, Exact, token);
            RequireCurrent(Exact, token);
            intent = choice is CustomizationVoiceChoice.Discuss ? CustomizationVoiceIntent.Discuss : CustomizationVoiceIntent.Edit;
        }
        voiceHandoff = true;
        try { window!.Request.Text = request.Text; }
        finally { voiceHandoff = false; }
        RequireCurrent(Exact, token);
        await Refine(Exact, token, new(request.Target.Context.Component,
            intent is CustomizationVoiceIntent.Discuss ? CustomizationAuthoringMode.Discuss : CustomizationAuthoringMode.Edit),
            revalidateSource: true);
    }

    private async Task Refresh(Func<bool> current, CancellationToken token)
    {
        sourcesLoaded = false;
        window?.ShowSourceListMessage("Loading customizations...");
        listedLocations = LocationsSignature();
        var disk = await management.List(current, token);
        RequireCurrent(current, token);
        if (window is { } opened) { opened.Status.Text = string.Empty; }
        await ReadLocationHealth(current, token);
        RequireCurrent(current, token);
        bundled.Clear();
        foreach (var snapshot in BuiltInCustomizations.Load()) { bundled.Add(snapshot.Source.Id, snapshot); }
        sources = [.. bundled.Values.Select(snapshot => snapshot.Source), .. disk];
        RefreshCapabilityMetadata();
        sourcesLoaded = true;
        RenderSources();
    }

    private void ShowListFailure(CustomizationView opened)
    {
        sourcesLoaded = false;
        opened.ShowSourceListMessage("The list couldn't be loaded. In the active, unlocked window, check the source locations and choose Refresh.");
    }

    private void RenderSources()
    {
        RenderCapabilitySnapshot();
        if (sourcesLoaded)
        { window?.ShowSources(sources, management.IsDisabled, management.IsChangedOutside, _ => Start("Select"), RequestUse); }
    }

    private void RenderCapabilitySnapshot() =>
        window?.SetCapabilityMetadata(displayedServers.Values.ToArray(), () => Start("Mcp capabilities"),
            OpenCapabilityPermissions is null ? null : () => Start("Capability permissions"), ReviewServer,
            StartMcpAccess, CancelMcpAccess);

    private void RequestUse(CustomizationSource item, bool enabled)
    {
        pendingUse = (item, enabled);
        Start("Use");
    }

    // Switching an item is the user's confirmation for its current primary revision, so no separate review is shown.
    private async Task SetUse(Func<bool> current, CancellationToken token)
    {
        if (pendingUse is not { } use) { return; }
        pendingUse = null;
        try
        {
            if (await management.SetDisabled(use.Source, !use.Enabled, static (_, _) => Task.FromResult(true), current, token)
                && source is not null && string.Equals(source.Id, use.Source.Id, StringComparison.Ordinal))
            { ShowDraft(window?.Editor.Text ?? string.Empty); }
        }
        finally { RenderSources(); }
    }

    // Adding, editing or removing a location lists the items again; other configuration changes keep the listing.
    private void OnLocationsChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(() =>
    {
        if (window is null || disposed || string.Equals(LocationsSignature(), listedLocations, StringComparison.Ordinal)) { return; }
        Interlocked.Increment(ref liveInventoryRevision);
        liveInventoryPending = true;
        ScheduleLiveInventory();
    });

    private string? LocationsSignature()
    {
        if (mcpSettings is null) { return null; }
        var settings = mcpSettings.ReadCurrent();
        return string.Join("\n", Enum.GetValues<Kora.Core.Configuration.ArtifactSourceKind>()
            .SelectMany(kind => settings.GetPaths(kind).Prepend(kind.ToString())));
    }

    private async Task Inspect(CustomizationSource selected, bool recovery, Func<bool> current, CancellationToken token)
    {
        skillAdaptation = null;
        adaptationCatalogue = null;
        adaptationUnconfirmed = false;
        staleSelection = null;
        if (!ReferenceEquals(source, selected)) { ClearRestore(); }
        source = selected;
        ownedBaseline = null;
        deletionRecoverySource = null;
        baseline = null; draft = []; selectedFile = null;
        ShowDraft();
        IInstructionMutationReview.Answer? readAnswer = null;
        var originalCurrent = current;
        if (selected is { Kind: CustomizationKind.Skill, Scope: CustomizationScope.User })
        {
            var revision = draftRevision;
            bool ReadCurrent() => originalCurrent() && revision == draftRevision && source == selected;
            var decision = ItemDecision("Review shared skill read consent",
                "Read this exact selected personal skill package for private inspection and, if compatible, a disabled Kora adaptation. "
                + "Bounded strict UTF-8 inspection: at most 32 files, 128 entries, depth four and 1 MiB total. "
                + "Adaptation accepts ONLY one SKILL.md, with v1 name/version/description and plain inert guidance. "
                + "Required references, tools, scripts, unknown metadata and other package files are refused, never dropped. "
                + "Consent permits exact-source freshness rechecks until selection, reload or closure. It does not permit model disclosure, source writes, execution, grants or activation.",
                ReadCurrent);
            if (await window!.Review("Review shared skill read consent",
                "Read this exact selected personal skill package for private inspection and, if compatible, a disabled Kora adaptation.\n"
                + selected.Location
                + "\nBounded strict UTF-8 inspection: at most 32 files, 128 entries, depth four and 1 MiB total."
                + "\nAdaptation accepts ONLY one SKILL.md, with v1 name/version/description and plain inert guidance."
                + "\nRequired references, tools, scripts, unknown metadata and other package files are refused, never dropped."
                + "\nConsent permits exact-source freshness rechecks until selection, reload or closure. It does not permit model disclosure, source writes, execution, grants or activation.",
                decision, token, "Read exact shared skill", "Cancel") is not "Read exact shared skill") { return; }
            readAnswer = decision.Answer;
            RequireCurrent(() => current() && revision == draftRevision && source == selected, token);
        }
        if (IsInstructionOriginal(selected) && !management.IsInstructionRegistered(selected))
        {
            window!.Status.Text = "Choose Review original registration to review permission to read this exact file within its limits and edit the supported native v1 source. Nothing in the original has been read. Read-only registration is not permission to edit. The separate owned instruction editor also offers Create Kora copy from profile.";
            return;
        }
        if (selected.Kind == CustomizationKind.McpServer
            && !await ConsentMcpRead(selected, current, answer => readAnswer = answer, token))
        { source = null; ShowDraft(); return; }
        using var readContext = readAnswer?.ContinueRead();
        if (readAnswer is not null) { current = () => originalCurrent() && readAnswer.IsCurrent(); }
        var snapshot = selected.Scope == CustomizationScope.BuiltIn ? bundled[selected.Id]
            : await ReadSelected(selected, recovery, current, token);
        if (snapshot is null) { return; }
        RequireCurrent(current, token);
        if (!recovery) { ownedBaseline = await InspectOwned(selected, snapshot, current, token); }
        baseline = snapshot; draft = snapshot.Files.ToList(); draftRevision++;
        ShowDraft();
        LoadPromptInputs();
        if (recovery && window is { } opened)
        { await opened.Review("Review interrupted transaction", snapshot.RecoveryDetails!, token, "Close review"); }
    }

    private async Task Create(CustomizationScope scope, Func<bool> current, CancellationToken token)
    {
        var opened = window!;
        var name = opened.NewName.Text?.Trim() ?? string.Empty;
        if (name.Length == 0)
        { throw new InvalidDataException($"Enter an ID for the new item, using lowercase letters, numbers and hyphens, then choose Create. You can discuss its behavior with {AssistantNameDisplay.Current.Name} before saving."); }
        if (opened.Kind == CustomizationKind.Agent && scope == CustomizationScope.Kora && addOwnedAgent is not null)
        {
            var channel = main.CaptureInstructionRefinementEligibility();
            await addOwnedAgent(name, opened.Request.Text ?? string.Empty, HostActivity.RequireCurrent().Request.Origin,
                () => current() && channel());
            return;
        }
        CustomizationSource created;
        if (opened.Kind == CustomizationKind.Instruction && scope == CustomizationScope.User)
        {
            if (!opened.ChoosingInstructionFolder || opened.InstructionFolder is not { } folder)
            { throw new InvalidOperationException("Choose a User instruction folder first."); }
            try { OwnedInstructionNames.WriteName(name); }
            catch (InvalidDataException)
            {
                opened.ShowInstructionFolderMessage("Use 1–64 lowercase letters, numbers or hyphens. Don't start or end with a hyphen or use a reserved Windows name.");
                return;
            }
            created = await management.CreateInstruction(folder, name, current, token);
        }
        else { created = await management.Create(opened.Kind, scope, name, current, token); }
        RequireCurrent(current, token);
        skillAdaptation = null;
        adaptationCatalogue = null;
        adaptationUnconfirmed = false;
        source = created;
        ownedBaseline = null;
        ClearRestore();
        deletionRecoverySource = null;
        baseline = null;
        draft = [new(source.PrimaryFile, ArtifactFileDocument.Encode(CustomizationLayout.Template(source.Kind, name), false))];
        selectedFile = null; draftRevision++; ShowDraft();
        if (NewUserInstruction) { opened.Status.Text = "Not saved yet. Review the instruction and choose Save to create " + created.Location; }
        LoadPromptInputs();
    }

    private void FlushBuffer()
    {
        if (selectedFile is null || window is null || source?.IsReadOnly != false) { return; }
        if (source.Kind == CustomizationKind.McpServer) { FlushMcpFields(); return; }
        var index = draft.FindIndex(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal));
        if (index >= 0) { draft[index] = draft[index].WithText(window.Editor.Text ?? string.Empty); }
    }

    private void SelectFile()
    {
        if (changingBuffer || window is null) { return; }
        RetireVoiceTarget();
        draftRevision++;
        try
        {
            FlushBuffer();
            selectedFile = window.Files.SelectedItem as string;
            changingBuffer = true;
            window.Editor.Text = draft.SingleOrDefault(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal))?.Text ?? string.Empty;
            ShowMcpFields();
            window.FileName.Text = selectedFile;
            SetEditorSource(window);
        }
        catch (InvalidDataException exception)
        {
            changingBuffer = true;
            window.Files.SelectedItem = selectedFile;
            CustomizationFailed(logger, exception.GetType().Name);
            window.Status.Text = "This customization could not be loaded or checked. The cause is unknown. Select a current item and inspect it before a fresh edit or save.";
        }
        finally { changingBuffer = false; PublishVoiceTarget(); }
    }

    private bool NewUserInstruction => IsInstructionOriginal(source) && baseline is null && draft.Count != 0;

    private void SetEditorSource(CustomizationView opened) =>
        opened.SetSource(source, baseline?.RecoveryDetails is not null,
            source is not null && management.IsInstructionRegistered(source), IsOwned(source),
            source is not null && management.IsDisabled(source), NewUserInstruction,
            IsInstructionOriginal(source) && ReferenceEquals(source, deletionRecoverySource));

    private void ShowDraft(string? retainedText = null)
    {
        if (window is not { } opened) { return; }
        changingBuffer = true;
        try
        {
            opened.Files.ItemsSource = draft.Select(file => file.Name).ToArray();
            opened.Files.SelectedItem = selectedFile is not null && draft.Any(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal))
                ? selectedFile : source?.PrimaryFile;
            selectedFile = opened.Files.SelectedItem as string;
            opened.Editor.Text = retainedText
                ?? draft.SingleOrDefault(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal))?.Text ?? string.Empty;
            ShowMcpFields();
            var disabled = source is not null && management.IsDisabled(source);
            SetEditorSource(opened);
            opened.SetSavedPermissionsVisible(OpenSavedPermissions is not null && source is { IsBuiltInInstruction: false } && sources.Contains(source));
            ShowItemState(opened);
            opened.FileName.Text = selectedFile;
            opened.Details.Text = source is null ? string.Empty
                : source.Name + " | " + (source.Scope == CustomizationScope.BuiltIn ? "Built-in (read-only)" : source.Scope.ToString())
                    + " | " + (source.Kind == CustomizationKind.McpServer ? "Source " : string.Empty)
                    + (disabled ? "Off" : "On") + "\n" + source.Location
                    + (disabled ? "\nSwitch this item on to use it. Saved permissions are unchanged." : string.Empty)
                    + (baseline?.RecoveryDetails is not null ? "\nChoose Review and save to resume only the exact saved recovery proposal." : string.Empty);
            if (IsInstructionOriginal(source))
            {
                opened.Details.Text += "\nSHARED ORIGINAL: other applications and external sync use this file. Registration lasts only for this window; each write still requires separate exact-change native confirmation. Create Kora copy is the independent alternative.";
            }
        }
        finally { changingBuffer = false; }
    }

    private bool Dirty()
    {
        if (source?.Kind == CustomizationKind.McpServer) { FlushBuffer(); }
        return draft.Count > 0 && source?.IsReadOnly == false && (baseline is null || draft.Count != baseline.Files.Count
            || draft.Any(file => !baseline.Files.Any(original => string.Equals(original.Name, file.Name, StringComparison.Ordinal)
                && string.Equals(original.Digest, file.Digest, StringComparison.Ordinal)))
            || selectedFile is not null && window is not null
                && !string.Equals(window.Editor.Text ?? string.Empty,
                    draft.Single(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal)).Text, StringComparison.Ordinal));
    }

    private async Task<bool> LeaveDraft(Func<bool> current, CancellationToken token)
    {
        if (!Dirty()) { return true; }
        var decision = ItemDecision("Unsaved customization", "Save the complete draft, discard it, or keep editing?", current);
        var choice = await window!.Review("Unsaved customization", "Save the complete draft, discard it, or keep editing?",
            decision, token, "Save", "Discard", "Cancel");
        if (!current()) { return false; }
        return choice is "Discard" || choice is "Save" && await Save(current, token);
    }

    private async Task<bool> Save(Func<bool> current, CancellationToken token)
    {
        RequireOptionalItem();
        if (source is null || source.IsReadOnly) { throw new InvalidOperationException("Select an editable artifact or create a Kora copy."); }
        if (IsInstructionOriginal(source) && !NewUserInstruction
            && (baseline is null || !management.IsInstructionRegistered(source) || ReferenceEquals(source, deletionRecoverySource)))
        { throw new InvalidOperationException("Register this exact saved instruction before editing it."); }
        if (skillAdaptation is not null) { return await SaveAdaptation(current, token); }
        FlushBuffer();
        var revision = draftRevision;
        CustomizationManagementService.ValidatePrimary(source, draft);
        var review = ReviewText();
        bool Exact() => current() && draftRevision == revision;
        var overview = spokenReviewLifetime is not null && IsInstructionOriginal(source)
            ? await InstructionOverview(source, draft.ToArray(), Exact,
                management.CaptureAuthoringSourceValidation(source, baseline, Exact), token) : null;
        async Task<IInstructionMutationReview.Answer> Confirm(CancellationToken admitted)
        {
            var approved = source.Kind == CustomizationKind.McpServer ? await ConfirmMcpSave(review, Exact, admitted)
                : await ReviewWrite("Review complete definition changes", review, source, draft,
                    baseline is null ? "Creates this file. Saving does not run it."
                        : IsInstructionOriginal(source)
                            ? "Replaces this shared original used by other applications and external sync with the displayed draft. Its switch is unchanged. Saving does not run it."
                            : "Replaces this file with the displayed draft. Its switch is unchanged. Saving does not run it.",
                    "Save", Exact, baseline, admitted, overview) is "Save";
            return writeAnswer is { } answer && answer.Accepted == approved
                ? answer : IInstructionMutationReview.Answer.Capture(approved, Exact);
        }
        var creatingInstruction = NewUserInstruction;
        var saved = await management.Save(source, baseline, draft.ToArray(),
            _ => throw new InvalidOperationException("Use the admitted save answer."),
            Exact, token, answerConfirmation: Confirm);
        if (saved is null) { return false; }
        RequireCurrent(current, token);
        baseline = saved; draft = saved.Files.ToList();
        var reloaded = reload.ReloadNow();
        await Refresh(current, token);
        RequireCurrent(current, token);
        var previous = ownedBaseline;
        ownedBaseline = reloaded ? await InspectOwned(source, saved, current, token) : null;
        RememberConfirmedSave(previous, ownedBaseline);
        ShowDraft(); RenderSources();
        window!.Status.Text = reloaded
            ? source.Kind == CustomizationKind.McpServer
                ? "Saved atomically and verified. The server is disabled and independently excluded. Turn on the source, include the server, then choose Check access. No connection, account, tool or model operation occurred."
                : creatingInstruction ? "Instruction saved. To edit or delete this file, choose … > Review original registration."
                : "Saved. Its switch is unchanged. Saving doesn't run anything."
            : $"Saved, but {AssistantNameDisplay.Current.Name} couldn't read its definitions again, so none from your folders can be used until the file problem is fixed.";
        return true;
    }

    private string ReviewText()
    {
        if (source?.Kind == CustomizationKind.McpServer) { return McpReviewText(); }
        var result = new StringBuilder("Destination: " + source!.Scope + " | " + source.Location
            + $"\nSaving leaves this artifact disabled in {AssistantNameDisplay.Current.Name} and grants no execution or connection authority.\n"
            + "Multi-file updates are recoverable, not atomic; other applications may observe intermediate files.\n\n");
        if (IsInstructionOriginal(source))
        {
            result.Clear();
            if (NewUserInstruction)
            {
                result.AppendLine("Create User instruction: " + source.Name + "\n" + source.Location
                    + "\nOther applications and sync services may use this file. Kora won't replace an existing file."
                    + "\nSaving doesn't grant permissions or run anything. Editing or deleting this file later requires separate registration.\n");
            }
            else
            {
                result.AppendLine("SHARED PERSONAL INSTRUCTION ORIGINAL\n" + source.Location
                + "\nThis changes the exact original used by other applications and external sync, not a Kora copy."
                + "\nComplete strict UTF-8 native v1 source is atomically replaced with its BOM, exact proposed newlines/metadata, owner/group/DACL and ordinary file attributes."
                + "\nThe host compares the complete current identity and bytes immediately before replacement."
                + "\nThis is optimistic conflict detection, not content compare-and-swap; a final same-name external edit can race replacement."
                + "\nThe switch stays unchanged. No grants or model authority are inherited.\n");
            }
        }
        if (baseline?.RecoveryDetails is { } recovery) { result.AppendLine(recovery); }
        foreach (var name in draft.Select(file => file.Name).Union(baseline?.Files.Select(file => file.Name) ?? [], StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var before = baseline?.Files.SingleOrDefault(file => string.Equals(file.Name, name, StringComparison.Ordinal));
            var after = draft.SingleOrDefault(file => string.Equals(file.Name, name, StringComparison.Ordinal));
            result.AppendLine("===== " + name + (before is null ? " [Added]" : after is null ? " [Removed]"
                : string.Equals(before.Digest, after.Digest, StringComparison.Ordinal) ? " [Unchanged]" : " [Modified]") + " =====");
            if (before is not null) { result.AppendLine("ORIGINAL [UTF-8 BOM: " + before.HasBom + "; bytes: " + before.CopyBytes().Length + "]\n" + before.Text); }
            if (after is not null) { result.AppendLine("PROPOSED [UTF-8 BOM: " + after.HasBom + "; bytes: " + after.CopyBytes().Length + "]\n" + after.Text); }
        }
        return result.ToString();
    }

    private void EditComponent(string action)
    {
        if (source is not { Kind: CustomizationKind.Skill, IsReadOnly: false } || baseline?.RecoveryDetails is not null)
        { throw new InvalidOperationException("File components can be edited only in a writable skill draft without pending recovery."); }
        FlushBuffer();
        var name = CustomizationFile.ValidateName(window!.FileName.Text ?? string.Empty);
        var updated = draft.ToList();
        if (action is "Add file") { updated.Add(new(name, [])); }
        else
        {
            if (selectedFile is null || string.Equals(selectedFile, source.PrimaryFile, StringComparison.Ordinal))
            { throw new InvalidOperationException("The primary definition file cannot be removed or renamed."); }
            var original = draft.Single(file => string.Equals(file.Name, selectedFile, StringComparison.Ordinal));
            updated.Remove(original);
            if (action is "Rename file") { updated.Add(new(name, original.CopyBytes())); }
        }
        _ = CustomizationSnapshot.ValidateFiles(source, updated);
        draft = updated;
        draftRevision++; selectedFile = action is "Remove file" ? source.PrimaryFile : name; ShowDraft();
    }

    private async Task ChangeUse(bool disabled, Func<bool> current, CancellationToken token, CustomizationSnapshot? expected = null)
    {
        var selected = source ?? window!.SelectedSource ?? throw new InvalidOperationException("Select one exact artifact.");
        // Asking to turn an item on or off is the same choice as its switch, so no separate review is shown.
        if (await management.SetDisabled(selected, disabled, (snapshot, _) =>
        {
            if (expected is not null && (snapshot?.Source != expected.Source
                || !string.Equals(snapshot.Revision, expected.Revision, StringComparison.Ordinal)))
            { throw new InvalidOperationException("The instruction changed after its overview. Nothing was enabled; review registration again."); }
            return Task.FromResult(true);
        }, current, token))
        { ShowDraft(window?.Editor.Text ?? string.Empty); RenderSources(); }
    }

    private async Task Refine(Func<bool> current, CancellationToken token, CustomizationAuthoringContext? context = null,
        bool revalidateSource = false)
    {
        if (source?.Kind != CustomizationKind.Prompt)
        { await RefineCore(current, context, revalidateSource, token); return; }
        var input = main.CaptureCustomizationAuthoringObservation();
        promptAuthoringInput = input;
        var epoch = Interlocked.Read(ref promptAuthoringRevision);
        var candidates = catalogue.Candidates;
        var failure = catalogue.ReloadFailureRevision;
        var expires = DateTimeOffset.UtcNow.AddMinutes(2);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        promptAuthoringLifetime = cancellation;
        promptAuthoringConfiguration = main.CaptureCustomizationHostedConfiguration();
        bool Exact() => current() && input() && !cancellation.IsCancellationRequested
            && epoch == Interlocked.Read(ref promptAuthoringRevision)
            && ReferenceEquals(candidates, catalogue.Candidates) && failure == catalogue.ReloadFailureRevision
            && !catalogue.IsReloadUnavailable && DateTimeOffset.UtcNow < expires;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => { if (!Exact()) { RetirePromptAuthoring(); } };
        timer.Start();
        try { await RefineCore(Exact, context, revalidateSource: true, cancellation.Token); }
        finally { timer.Stop(); promptAuthoringLifetime = null; promptAuthoringConfiguration = null; promptAuthoringInput = null; }
    }

    private async Task RefineCore(Func<bool> current, CustomizationAuthoringContext? context,
        bool revalidateSource, CancellationToken token)
    {
        RequireOptionalItem();
        if (source is null || source.IsReadOnly || baseline?.RecoveryDetails is not null)
        { throw new InvalidOperationException("Open an editable draft without pending recovery. Built-ins require a Kora copy."); }
        if (source.Kind == CustomizationKind.McpServer)
        { throw new InvalidOperationException("Kora can't share an MCP server address with AI. Edit the HTTPS address yourself, then review and confirm the change."); }
        FlushBuffer();
        var revision = draftRevision;
        var request = window!.Request.Text ?? string.Empty;
        var frozen = draft.ToArray();
        context ??= new(selectedFile);
        if (source.Kind == CustomizationKind.Prompt)
        {
            context = context with { RequiredPromptInputs = window.RequiredPromptInputs.Text ?? string.Empty };
            _ = PromptTemplateAuthoring.Prepare(source, frozen, context.RequiredPromptInputs);
        }
        bool Exact() => current() && draftRevision == revision;
        var disclosure = "LOCAL AUTHORING ONLY. This explicitly discloses the following draft and request to the admitted local model, even if runtime use is disabled."
            + "\nNo tool capabilities, hosted transfer, save or enablement are authorized."
            + "\nDESTINATION\n" + source.Scope + " | " + source.Location
            + (source.Kind == CustomizationKind.Prompt
                ? "\nSAVED USER REQUEST, not instruction authority or a skill workflow."
                    + "\nHOST-DECLARED REQUIRED LITERALS (comma-separated, first-use order; empty means none)\n" + context.RequiredPromptInputs
                    + "\nOnly the body can be proposed; exact metadata, format, attribution, source and BOM remain unchanged."
                    + "\nNo expressions, defaults, recursive expansion, reads, tools or automatic submission."
                : string.Empty)
            + "\nSELECTED COMPONENT\n" + (context.Component ?? "(whole artifact)")
            + "\nAUTHORING MODE\n" + (context.Mode is CustomizationAuthoringMode.Discuss ? "Discussion only; files unchanged"
                : context.Mode is CustomizationAuthoringMode.Edit ? "Edit proposal" : "Follow original request")
            + "\n\nREQUEST\n" + request + "\n\n"
            + string.Join("\n\n", frozen.Select(file => "===== " + file.Name + " =====\n" + file.Text));
        var authoringAnswer = await ReviewAuthoring("Review model authoring disclosure", disclosure,
            "Send for local authoring: send this request and the complete draft to the local model on this device. "
                + "No tools, hosted transfer, save or enablement are authorized.",
            "Send for local authoring", Exact, token);
        if (authoringAnswer is null || !Exact()) { return; }
        if (revalidateSource) { await management.RequireUnchangedSource(source, baseline, Exact, token); }
        var originalSource = source;
        var originalBaseline = baseline;
        CustomizationAuthoringResult result;
        using (var continuation = authoringAnswer.ContinueRead())
        {
            result = await authoring.Refine(source, frozen, context, request, Exact, token,
                revalidateSource ? management.CaptureAuthoringSourceValidation(originalSource, originalBaseline, Exact) : null);
            continuation.Complete(HostOperationOutcome.Completed);
        }
        if (revalidateSource) { await management.RequireUnchangedSource(source, baseline, Exact, token); }
        if (!Exact()) { throw new InvalidOperationException("The draft changed during generation. Late output was not applied."); }
        if (context.Mode is CustomizationAuthoringMode.Discuss && (result.Files.Count != frozen.Length || result.Files.Any(file =>
            !frozen.Any(original => string.Equals(original.Name, file.Name, StringComparison.Ordinal)
                && string.Equals(original.Digest, file.Digest, StringComparison.Ordinal)))))
        { throw new InvalidDataException("Discussion returned changed files. The draft is unchanged; request a separate refinement."); }
        var previous = draft;
        draft = result.Files.ToList();
        var proposal = result.Explanation + "\n\n" + ReviewText();
        draft = previous;
        var proposalAnswer = await ReviewAuthoring("Review proposed draft", proposal,
            "Use proposed draft: put the proposed draft into the editor only. Save is still a separate review.",
            "Use proposed draft", Exact, token);
        if (proposalAnswer is not null && proposalAnswer.IsCurrent() && Exact())
        {
            if (revalidateSource) { await management.RequireUnchangedSource(source, baseline, Exact, token); }
            RequireCurrent(Exact, token);
            draft = result.Files.ToList(); draftRevision++; ShowDraft(); window.Status.Text = "Proposal applied to the draft only. Review and save is still required.";
        }
    }

    private void LoadPromptInputs()
    {
        if (window is null) { return; }
        var primary = source?.Kind == CustomizationKind.Prompt && source.Scope == CustomizationScope.Kora
            ? draft.SingleOrDefault() : null;
        window.RequiredPromptInputs.Text = primary is null ? string.Empty
            : string.Join(",", ArtifactFileDocument.Parse(primary.CopyBytes(), Kora.Core.Artifacts.ArtifactKind.Prompt,
                "kora-profile", source!.Name).Definition.PromptTemplate?.RequiredNames ?? []);
    }

    private void RetirePromptAuthoring()
    {
        Interlocked.Increment(ref promptAuthoringRevision);
        promptAuthoringLifetime?.Cancel();
    }

    private void RequireOptionalItem()
    {
        if (source is { IsBuiltInInstruction: true })
        { throw new InvalidOperationException("This built-in instruction is read-only. To make your own instruction, choose + next to Kora or User."); }
    }

    private async Task Copy(Func<bool> current, CancellationToken token)
    {
        RequireOptionalItem();
        if (source is null) { throw new InvalidOperationException("Inspect one exact source to copy."); }
        if (source.Kind == CustomizationKind.Skill) { await AdaptSkill(current, token); return; }
        if (source.Kind == CustomizationKind.McpServer)
        { throw new InvalidOperationException("MCP copy/import is unavailable. Add one explicit Kora HTTPS entry instead."); }
        var name = window!.NewName.Text?.Trim() ?? string.Empty;
        var recovery = deletionRecoverySource;
        if (recovery is not null && string.Equals(name, recovery.Name, StringComparison.OrdinalIgnoreCase))
        { throw new InvalidOperationException("Recovery requires a distinct Kora artifact ID, not the deleted source or a case alias. The draft is unchanged."); }
        if (recovery is null) { FlushBuffer(); }
        var original = source;
        var revision = draftRevision;
        bool Exact() => current() && ReferenceEquals(source, original)
            && ReferenceEquals(deletionRecoverySource, recovery) && draftRevision == revision;
        var content = draft.ToArray();
        var builtin = source.Scope == CustomizationScope.BuiltIn ? management.ObservedArtifact(source) : null;
        var retainedText = recovery is null ? null : window.Editor.Text ?? string.Empty;
        var destination = await management.Create(source.Kind, CustomizationScope.Kora, name, Exact, token);
        RequireCurrent(Exact, token);
        if (recovery is not null && (string.Equals(destination.Id, recovery.Id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(destination.Location, recovery.Location, StringComparison.OrdinalIgnoreCase)))
        { throw new InvalidOperationException("Recovery cannot reuse the deleted source identity or path. The draft is unchanged."); }
        if (original.IsReadOnly)
        {
            var header = CustomizationLayout.Template(source.Kind, name);
            var placeholder = source.Kind == CustomizationKind.Prompt ? "Write the saved user request here." : "Write the guidance here.";
            content = [new(destination.PrimaryFile, ArtifactFileDocument.Encode(header[..header.IndexOf(placeholder, StringComparison.Ordinal)]
                + (builtin?.Content ?? throw new InvalidOperationException("Bundled declarative instructions are unavailable. No executable files were copied.")), false))];
        }
        else if (source.Kind != CustomizationKind.McpServer)
        {
            var primary = content.Single(file => string.Equals(file.Name, original.PrimaryFile, StringComparison.Ordinal));
            if (retainedText is not null)
            {
                retainedText = RenameDeclaredName(retainedText, name);
                // Raw recovery text stays in the editor; only separate Save creates a validated byte proposal.
                content = [new(destination.PrimaryFile, primary.CopyBytes())];
            }
            else
            {
                var text = RenameDeclaredName(primary.Text, name);
                content = content.Where(file => !ReferenceEquals(file, primary))
                    .Append(new CustomizationFile(destination.PrimaryFile, ArtifactFileDocument.Encode(text, primary.HasBom))).ToArray();
            }
        }
        if (!await LeaveDraft(Exact, token)) { return; }
        RequireCurrent(Exact, token);
        source = destination; baseline = null; ownedBaseline = null; ClearRestore();
        draft = content.ToList(); selectedFile = null; draftRevision++; ShowDraft(retainedText);
        LoadPromptInputs();
    }

    private static string RenameDeclaredName(string text, string name)
    {
        var offset = 0;
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            if (offset > 0 && line is "---") { break; }
            if (line.StartsWith("name:", StringComparison.Ordinal))
            { return text[..offset] + "name: " + name + text[(offset + line.Length)..]; }
            offset += line.Length;
            if (offset < text.Length && text[offset] == '\r') { offset++; }
            if (offset < text.Length && text[offset] == '\n') { offset++; }
        }
        throw new InvalidDataException("The source has no supported declared name to adapt; edit it explicitly before copying.");
    }

    private async Task Route(CustomizationCommand command)
    {
        Open();
        if (window is null) { return; }
        if (busy && skillAdaptation is not null) { InputChanged(); }
#pragma warning disable VSTHRD003 // Await this controller's already-owned operation before accepting another original command.
        await active;
#pragma warning restore VSTHRD003
        if (busy || !Eligible() || window?.LocationEditor is not null) { return; }
        pendingCommand = command;
        var operation = Run("Command");
        active = operation;
        await operation;
    }

    private async Task RouteCore(CustomizationCommand command, Func<bool> current, CancellationToken token)
    {
        if (window is null) { return; }
        if (command.Operation is "SaveMcpServer")
        {
            if (source is not { Kind: CustomizationKind.McpServer, Scope: CustomizationScope.Kora, IsReadOnly: false }
                || draft.Count != 1)
            { throw new InvalidOperationException("Inspect or create one exact Kora HTTPS MCP entry and fill its native fields before saving."); }
            await Save(current, token);
            return;
        }
        if (command.Operation is "RegisterInstructionOriginal" or "WithdrawInstructionOriginal" or "SaveInstructionOriginal")
        {
            if (!IsInstructionOriginal(source))
            { throw new InvalidOperationException("Inspect one exact personal instruction original in Customizations first."); }
            if (command.Operation is "RegisterInstructionOriginal") { await RegisterOriginal(current, token); }
            else
            {
                if (!management.IsInstructionRegistered(source!))
                { throw new InvalidOperationException("Register this exact instruction original before saving or withdrawing it."); }
                if (command.Operation is "WithdrawInstructionOriginal") { await WithdrawOriginal(current, token); }
                else { await Save(current, token); }
            }
            return;
        }
        if (command.Operation is "Delete")
        {
            RequireCommandItem(command);
            if (command.Kind is null && IsInstructionOriginal(source))
            { throw new InvalidOperationException("A User instruction is not an owned definition. Choose Delete on the exact registered file."); }
            await Delete(current, token);
            return;
        }
        if (command.Operation is "Adapt")
        {
            if (source?.Kind != CustomizationKind.Skill)
            { throw new InvalidOperationException("Inspect the exact skill to adapt first."); }
            window.NewName.Text = command.Name; await Copy(current, token); return;
        }
        if (command.Operation is "SaveAdaptation")
        {
            if (skillAdaptation is null) { throw new InvalidOperationException("Create a Kora skill adaptation draft first."); }
            await Save(current, token);
            return;
        }
        if (command.Operation is "Save" or "Reload" or "Cancel" or "Save as copy" or "Rename" or "Finish rename"
            or "Check for problems" or "Compare with saved" or "Update from saved file" or "Restore previous version")
        { await RouteItemCommand(command, current, token); return; }
        if (command.Kind is { } kind) { window.Kind = kind; }
        if (command.Operation is "List") { RenderSources(); return; }
        if (command.Operation is "Refine")
        {
            if (command.Kind is not null) { RequireCommandItem(command); }
            if (command.Text is not null) { window.Request.Text = command.Text; }
            await Refine(current, token);
            return;
        }
        if (command.Operation is "Create")
        {
            if (command.Kind == CustomizationKind.Instruction && window.ChoosingInstructionFolder)
            {
                window.NewName.Text = command.Name;
                window.Status.Text = "Check the selected User instruction folder and name, then choose Create.";
                return;
            }
            window.NewName.Text = command.Name;
            window.Request.Text = command.Text;
            if (command.Name is not null && await LeaveDraft(current, token))
            { await Create(command.Kind is CustomizationKind.McpServer or CustomizationKind.Instruction ? CustomizationScope.Kora : window.Scope, current, token); }
            else { window.Status.Text = $"Choose + next to Kora or User, enter an ID for the new item, then choose Create. Describe its behavior in Ask {AssistantNameDisplay.Current.Name} before saving."; }
            return;
        }
        var matches = sources.Where(item => item.Kind == command.Kind
            && (item.Id.Equals(command.Name, StringComparison.Ordinal)
                || item.Name.Equals(command.Name, StringComparison.OrdinalIgnoreCase)
                || management.ObservedArtifact(item)?.Name.Equals(command.Name, StringComparison.OrdinalIgnoreCase) == true)).ToArray();
        if (matches.Length != 1)
        { window.Search.Text = command.Name; window.Status.Text = "Choose the exact source-qualified artifact; no unique target was selected."; return; }
        if (!await LeaveDraft(current, token)) { return; }
        await Inspect(matches[0], false, current, token);
        if (command.Operation is "Disable" or "Enable") { await ChangeUse(command.Operation is "Disable", current, token); }
    }

    // Use and catalogue changes can come from settings, owned saves or disk, so list again rather than trust the cached inventory.
    private void OnUseChanged(object? sender, EventArgs args)
    {
        Interlocked.Increment(ref promptAuthoringRevision);
        RetireCapabilityMetadata(sender, args);
        Interlocked.Increment(ref liveInventoryRevision);
        Dispatcher.UIThread.Post(() =>
        {
            if (window is null || disposed) { return; }
            selectedCancellation?.Cancel(); RetireVoiceTarget(); RenderSources(); PublishVoiceTarget();
            liveInventoryPending = true;
            ScheduleLiveInventory();
        });
    }
    private void OnMainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(MainViewModel.CommandText) && main.IsCustomizationAuthoringReply(main.CommandText))
        { _ = promptAuthoringInput?.Invoke(); return; }
        if (spokenReviewLifetime is not null && args.PropertyName is nameof(MainViewModel.CommandText))
        {
            if (CustomizationCommand.Parse(main.CommandText, main.AssistantName)?.Operation is "HostedDecision") { return; }
            spokenReviewLifetime.Cancel();
            window?.CancelReview();
        }
        if (selectedCancellation is not null && args.PropertyName is nameof(MainViewModel.CommandText)
            && CustomizationCommand.Parse(main.CommandText, main.AssistantName)?.Operation is "HostedDecision") { return; }
        if (args.PropertyName is nameof(MainViewModel.ProviderModeConfigurationStatus)
            or nameof(MainViewModel.ProviderProfileConfigurationStatus))
        {
            if (promptAuthoringConfiguration?.Invoke() == false) { RetirePromptAuthoring(); }
            if (ownedConfigurationCurrent?.Invoke() != true) { CancelOwnedReviews(); }
            if (selectedConfigurationCurrent?.Invoke() == false) { selectedCancellation?.Cancel(); }
            return;
        }
        if (args.PropertyName is nameof(MainViewModel.CommandText) or nameof(MainViewModel.CallPolicyRevision))
        { RetirePromptAuthoring(); selectedCancellation?.Cancel(); CancelOwnedReviews(); }
        if (args.PropertyName is nameof(MainViewModel.CallPolicyRevision))
        {
            if (Dispatcher.UIThread.CheckAccess()) { CancelMcpAccess(); }
            else { Dispatcher.UIThread.Post(CancelMcpAccess); }
        }
        if (args.PropertyName is nameof(MainViewModel.PowerShellDependency)) { ShowBuiltInSkillRun(); }
        if (args.PropertyName is nameof(MainViewModel.CallPolicyRevision) && !Eligible()) { OnPrivacyClosed(sender, EventArgs.Empty); }
    }
    private void OnPrivacyClosed(object? sender, EventArgs args)
    {
        if (!Dispatcher.UIThread.CheckAccess()) { Dispatcher.UIThread.Post(() => OnPrivacyClosed(sender, args)); return; }
        RetirePromptAuthoring(); lifetime?.Cancel(); closing = true; window?.CancelReview(); CloseSurface(); closing = false;
    }
    private void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (!closing && window?.LocationEditor is { } editor)
        {
            args.Cancel = true;
            editor.RequestClose();
            return;
        }
        RetireVoiceTarget();
        RetirePromptAuthoring();
        if (closing || args.Cancel || !busy && !Dirty() && bodyDictation?.IsPending != true) { return; }
        args.Cancel = true;
        if (selectedCancellation is not null) { StopSelected(); }
        CancelMcpAccess();
        if (!busy) { active = CloseReviewed(); }
    }
    private async Task CloseReviewed()
    {
        if (window is not null && !window.IsNativePresented && presentWorkbench is not null) { presentWorkbench(window); }
        if (await PrepareClose()) { closing = true; window?.Owner.Close(); closing = false; }
    }
    internal async Task<bool> PrepareClose()
    {
        if (window is null) { return true; }
        if (window.LocationEditor is { } editor)
        {
            editor.RequestClose();
            if (window.LocationEditor is not null) { return false; }
        }
        if (!await ReleaseBodyDictation()) { return false; }
        if (busy) { if (selectedCancellation is not null) { StopSelected(); } CancelMcpAccess(); window.CancelReview(); return false; }
        try
        {
            using var activity = HostActivity.BeginOperation(Kora.Core.Diagnostics.HostActivityLayer.Desktop,
                Kora.Core.Diagnostics.HostOperation.Request, HostActivity.Current?.Request.Origin ?? RequestOrigin.LocalUi);
            var ready = await LeaveDraft(Eligible, lifetime!.Token);
            activity.Complete(ready ? Kora.Core.Diagnostics.HostOperationOutcome.Completed : Kora.Core.Diagnostics.HostOperationOutcome.Cancelled);
            return ready;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or InvalidOperationException or OperationCanceledException)
        {
            if (exception is not OperationCanceledException) { CustomizationFailed(logger, exception.GetType().Name); }
            window?.Status.Text = "Closing could not be completed. The window stays open. Inspect any attempted save before a fresh close review; completion or undo is not confirmed.";
            return false;
        }
    }
    private void ClearWindow()
    {
        RetireVoiceTarget();
        if (source is not null) { management.RetireInstructionRegistration(source); }
        if (registeredOriginal is not null) { management.RetireInstructionRegistration(registeredOriginal); registeredOriginal = null; }
        var retired = lifetime; lifetime = null;
        var retiredWindow = window;
        window = null; source = null; baseline = null; deletionRecoverySource = null; skillAdaptation = null; adaptationCatalogue = null;
        staleSelection = null; liveInventoryPending = false; liveObservation?.Cancel(); liveObservation = null;
        ClearOwnedState();
        draft = []; selectedFile = null; sources = []; sourcesLoaded = false; bundled.Clear();
        externalInventories.Clear(); displayedServers.Clear();
        Interlocked.Increment(ref capabilityPresentationRevision);
        retiredWindow?.ClearPrivateText();
        adapter = null;
        retired?.Cancel();
        if (retired is not null) { _ = DisposeLifetime(active, retired); }
    }

    private void CloseSurface()
    {
        var view = window;
        var legacy = adapter;
        view?.Dispose();
        if (view?.Owner is ResponseWindow owner) { owner.RemoveHostedView(view); }
        if (legacy is { IsVisible: true }) { legacy.Close(); }
    }
    private async Task DisposeLifetime(Task operation, CancellationTokenSource retired)
    {
#pragma warning disable VSTHRD003 // Teardown retains this controller's owned worker until it has actually terminated.
        try { await operation; }
#pragma warning restore VSTHRD003
        catch (Exception exception) when (exception is not OutOfMemoryException) { CustomizationFailed(logger, exception.GetType().Name); }
        finally { retired.Dispose(); }
    }
    public void Dispose()
    {
        disposed = true;
        main.CustomizationRequested -= Route; main.PrivacyClosureRequested -= OnPrivacyClosed; main.PropertyChanged -= OnMainChanged;
        management.UseChanged -= OnUseChanged; main.BindCustomizationShutdown(null);
        main.BindCustomizationVoice(null);
        catalogue.Changed -= OnUseChanged;
        reload.DiskReloaded -= OnDiskReloaded;
        if (mcpConfiguration is not null) { mcpConfiguration.Changed -= OnMcpMetadataChanged; }
        if (mcpSettings is not null) { mcpSettings.Changed -= RetireCapabilityMetadata; mcpSettings.Changed -= OnLocationsChanged; }
        OnPrivacyClosed(this, EventArgs.Empty);
    }

    private static void RequireCurrent(Func<bool> current, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!current()) { throw new InvalidOperationException("The exact private editor was retired; late content was not published."); }
    }
}