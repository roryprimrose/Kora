using System.ComponentModel;

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using Kora.Application.Hosting;
using Kora.Application.Skills;
using Kora.Application.ViewModels;
using Kora.Core.Auditing;
using Kora.Core.Hosting;
using Kora.Windows.Skills.RuntimeSetup;
using SkillRuntimeSetupAction = Kora.Application.Skills.SkillReviewCommand.RuntimeOperation;

namespace Kora;

/// <summary>
/// The built-in skills' PowerShell registration, shown in place on the Settings > Readiness PowerShell card. Its cog
/// menu starts Check, Prepare, Verify or Forget; each change is reviewed here and needs a separate Approve.
/// </summary>
internal sealed class BundledRuntimeSetupCard : StackPanel, ISkillRuntimeSetupVoiceTarget, IDisposable
{
    private readonly MainViewModel main;
    private readonly WindowsBundledRuntimeSetup setup;
    private readonly Func<bool> current;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Classes = { "settings-description" } };
    private readonly Kora.Controls.FeedbackActionsView statusFeedback = new();
    private readonly TextBox details = new()
    {
        IsReadOnly = true, IsUndoEnabled = false, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 260,
    };
    private readonly Button approve = new() { Content = "Approve exact registration operation", IsVisible = false };
    private readonly Button decline = new() { Content = "Decline", IsVisible = false };
    private readonly Button cancel = new() { Content = "Cancel", IsVisible = false };
    private CancellationTokenSource? cancellation;
    private TaskCompletionSource<bool>? decision;
    private volatile bool retired;
    private int attached;
    private Task ownedOperation = Task.CompletedTask;
    private RequestOrigin operationOrigin;
    private Func<bool>? confirmationEligible;
    private bool readbackComplete;
    private BundledRuntimeSetupPlan? pendingPlan;
    private SecurityAuditInitiator? decisionInitiator;

    public bool IsCurrent => !retired && Volatile.Read(ref attached) == 1 && IsEffectivelyVisible && current()
        && main.CanRevealPrivatePresentation && main.IsSkillReviewCallEligible;

    internal bool IsBusy => cancellation is not null;

    internal BundledRuntimeSetupCard(MainViewModel main, WindowsBundledRuntimeSetup setup, Func<bool> current)
    {
        this.main = main;
        this.setup = setup;
        this.current = current;
        statusFeedback.Model = main;
        Spacing = 8;
        AutomationProperties.SetName(status, "Built-in skill PowerShell registration status");
        AutomationProperties.SetName(details, "Exact complete installed file inventory and licence disclosure");
        approve.Click += (_, _) =>
        {
            if (readbackComplete) { decision?.TrySetResult(true); }
        };
        decline.Click += (_, _) => decision?.TrySetResult(false);
        cancel.Click += (_, _) => cancellation?.Cancel();
        details.IsVisible = false;
        Children.Add(status);
        Children.Add(statusFeedback);
        Children.Add(details);
        Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { approve, decline, cancel } });
        status.Text = setup.Description;
        AttachedToVisualTree += (_, _) =>
        {
            Volatile.Write(ref attached, 1);
            if (!retired) { main.BindSkillRuntimeSetupVoice(this, this); }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            Volatile.Write(ref attached, 0);
            main.UnbindSkillRuntimeSetupVoice(this);
            Reset();
        };
        main.PrivacyClosureRequested += PrivacyClosed;
        main.PropertyChanged += MainChanged;
    }

    internal Task RunAsync(BundledRuntimeSetupOperation? operation) =>
        Start(operation, RequestOrigin.LocalUi, static () => true, null, null);

    private Task Start(BundledRuntimeSetupOperation? operation, RequestOrigin origin, Func<bool> eligible,
        Func<string, Func<bool>, CancellationToken, Task>? speak, TaskCompletionSource? ready)
    {
        if (cancellation is not null || retired)
        { throw new InvalidOperationException("Runtime setup is busy or retired. Cancel and join before a fresh review."); }
        ownedOperation = RunCoreAsync(operation, origin, eligible, speak, ready);
        return ownedOperation;
    }

    public async Task<string> ExecuteAsync(SkillRuntimeSetupAction action, RequestOrigin origin, Func<bool> eligible,
        Func<string, Func<bool>, CancellationToken, Task> speak)
    {
        if (!IsCurrent || !eligible())
        { throw new UnauthorizedAccessException("The exact runtime setup or original input is no longer current."); }
        if (action == SkillRuntimeSetupAction.Cancel)
        {
            cancellation?.Cancel();
            decision?.TrySetResult(false);
#pragma warning disable VSTHRD003 // Join this card's exact operation after cancellation; its UI continuations remain asynchronous.
            await ownedOperation;
#pragma warning restore VSTHRD003
            const string cancelled = "PowerShell setup was cancelled and its file access has finished. Check the registration before a new review. No runtime was run.";
            SetSetupFeedback(cancelled, eligible);
            return cancelled;
        }
        if (action == SkillRuntimeSetupAction.Confirm)
        {
            var pending = decision;
            var plan = pendingPlan;
            if (pending is null || plan is null || !readbackComplete)
            { throw new InvalidOperationException("Review the exact runtime operation on this original channel before confirming."); }
            confirmationEligible = eligible;
            if (origin == RequestOrigin.ActivatedVoice)
            {
                if (operationOrigin != RequestOrigin.ActivatedVoice)
                {
                    readbackComplete = false;
                    approve.IsEnabled = false;
                    try
                    {
                        await speak(plan.VoiceReadback, () => IsCurrent && eligible() && ReferenceEquals(pending, decision), cancellation!.Token);
                    }
                    catch
                    {
                        cancellation?.Cancel();
#pragma warning disable VSTHRD003 // A failed readback must join this same pending operation before returning the failure.
                        await ownedOperation;
#pragma warning restore VSTHRD003
                        throw;
                    }
                    finally { approve.IsEnabled = true; }
                    readbackComplete = true;
                }
                if (!IsCurrent || !eligible() || !ReferenceEquals(pending, decision))
                { throw new UnauthorizedAccessException("Runtime confirmation retired during readback."); }
                decisionInitiator = SecurityAuditInitiator.VoiceCommand;
            }
            pending.TrySetResult(true);
#pragma warning disable VSTHRD003 // The separate decision joins the same pending plan/request, never a replacement operation.
            await ownedOperation;
#pragma warning restore VSTHRD003
            return CurrentStatus(eligible);
        }
        var operation = action switch
        {
            SkillRuntimeSetupAction.Inspect => (BundledRuntimeSetupOperation?)null,
            SkillRuntimeSetupAction.Prepare => BundledRuntimeSetupOperation.Prepare,
            SkillRuntimeSetupAction.Verify => BundledRuntimeSetupOperation.Verify,
            SkillRuntimeSetupAction.Forget => BundledRuntimeSetupOperation.Forget,
            _ => throw new ArgumentOutOfRangeException(nameof(action)),
        };
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var work = Start(operation, origin, eligible, speak, ready);
        await Task.WhenAny(ready.Task, work);
        if (work.IsCompleted) { await work; }
        return CurrentStatus(eligible);
    }

    private async Task RunCoreAsync(BundledRuntimeSetupOperation? operation, RequestOrigin origin, Func<bool> eligible,
        Func<string, Func<bool>, CancellationToken, Task>? speak, TaskCompletionSource? ready)
    {
        using var lifetime = new CancellationTokenSource();
        cancellation = lifetime;
        operationOrigin = origin;
        confirmationEligible = null;
        readbackComplete = false;
        decisionInitiator = null;
        cancel.IsVisible = true;
        var revision = main.CallPolicyRevision;
        bool Current() => IsCurrent && eligible() && (confirmationEligible?.Invoke() ?? true)
            && revision == main.CallPolicyRevision && !lifetime.IsCancellationRequested;
        try
        {
            await HostRequestRunner.RunAsync(origin, async () =>
            {
                if (!Current()) { throw new UnauthorizedAccessException("Current original-user runtime review is unavailable."); }
                if (operation is null)
                {
                    var state = await setup.InspectAsync(lifetime.Token);
                    if (!Current()) { throw new UnauthorizedAccessException("Runtime inspection retired before private publication."); }
                    status.Text = state.Description;
                    ShowDetails(DescribeInventory(state));
                    if (origin == RequestOrigin.ActivatedVoice)
                    {
                        await speak!(state.Description + "\n" + DescribeInventory(state)
                            + "\nInspection only; no registration changed and no runtime was executed.", Current, lifetime.Token);
                        if (!Current()) { throw new UnauthorizedAccessException("Runtime inspection retired during readback."); }
                    }
                    return;
                }
                var plan = await setup.ReviewAsync(operation.Value, Current, lifetime.Token);
                if (!Current()) { throw new UnauthorizedAccessException("Runtime review retired before private publication."); }
                ShowDetails(plan.Disclosure + "\n\n" + DescribeInventory(plan.Expected));
                if (origin == RequestOrigin.ActivatedVoice)
                {
                    await speak!(plan.VoiceReadback, Current, lifetime.Token);
                    if (!Current()) { throw new UnauthorizedAccessException("Runtime review retired during readback."); }
                }
                var pendingDecision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                decision = pendingDecision;
                pendingPlan = plan;
                readbackComplete = true;
                approve.IsVisible = decline.IsVisible = true;
                status.Text = "Check the details, then choose Approve or Decline. You can also say confirm skill runtime setup or cancel skill runtime setup.";
                ready?.TrySetResult();
                using var cancelled = lifetime.Token.Register(() => pendingDecision.TrySetCanceled(lifetime.Token));
                var consent = await pendingDecision.Task;
                approve.IsVisible = decline.IsVisible = false;
                var result = await setup.ApplyAsync(plan, consent, lifetime.Token, decisionInitiator);
                if (!Current()) { throw new UnauthorizedAccessException("Runtime result retired before private publication."); }
                status.Text = result.Description;
                ShowDetails(DescribeInventory(result));
            });
        }
        catch (OperationCanceledException)
        {
            if (IsCurrent && eligible())
            {
                SetSetupFeedback("PowerShell setup was cancelled. The registration may have changed. Choose Check built-in skill setup to inspect it before a new review. No runtime was run.",
                    () => eligible() && revision == main.CallPolicyRevision);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
            or System.ComponentModel.Win32Exception or System.Security.SecurityException or PlatformNotSupportedException
            or System.Security.Cryptography.CryptographicException)
        {
            main.LogSettingsFeedbackFailure(exception);
            if (IsCurrent && eligible())
            {
                SetSetupFeedback("The PowerShell registration operation could not be confirmed. Choose Check built-in skill setup to inspect its saved state. If the saved registration is invalid, no replacement runtime will be chosen automatically; no safe repair is available from this message.",
                    () => eligible() && revision == main.CallPolicyRevision);
                ShowDetails(string.Empty);
            }
        }
        finally
        {
            decision = null;
            pendingPlan = null;
            readbackComplete = false;
            confirmationEligible = null;
            approve.IsVisible = decline.IsVisible = false;
            cancel.IsVisible = false;
            cancellation = null;
        }
    }

    private void SetSetupFeedback(string text, Func<bool> source) =>
        statusFeedback.SetStatusFeedback(status, text,
            [new(ResponseActionKind.OpenSettings, "Open Readiness", "settings.readiness")],
            () => IsCurrent && source());

    private string CurrentStatus(Func<bool> source)
    {
        if (status.Text is { } text) { return text; }
        const string unconfirmed = "The PowerShell registration operation could not be confirmed. Use Check built-in skill setup to inspect it before a new review.";
        SetSetupFeedback(unconfirmed, source);
        return unconfirmed;
    }

    private void ShowDetails(string text)
    {
        details.Text = text;
        details.IsVisible = text.Length != 0;
    }

    private static string DescribeInventory(BundledRuntimeInspection state) => state.Installation is { } installed
        ? $"Host-selected executable: {installed.Executable}\nVersion: {installed.Version}\n"
            + $"{installed.Files.Count} files, {installed.Bytes:N0} existing bytes; no acquisition or staging.\n"
            + "No executable search/PATH fallback. Installed files are not permission to load ambient modules or children.\n"
            + string.Join('\n', installed.Files.Select(file => $"{file.Name} | {file.Bytes} bytes | SHA-256 {file.Digest}"))
        : state.InstallationInspected
            ? "No supported independently protected Program Files PowerShell installation was observed. No executable was searched elsewhere or started."
            : "Only the Kora registration was inspected/forgotten. Runtime files were not inspected, modified or removed.";

    private void PrivacyClosed(object? sender, EventArgs args) => Reset();

    private void MainChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (string.Equals(args.PropertyName, nameof(MainViewModel.CallPolicyRevision), StringComparison.Ordinal)) { Reset(); }
    }

    // Any pending review or running operation stops; the card itself stays available for a fresh action.
    private void Reset()
    {
        cancellation?.Cancel();
        decision?.TrySetResult(false);
        approve.IsVisible = decline.IsVisible = false;
        ShowDetails(string.Empty);
        if (!retired) { status.Text = setup.Description; }
    }

    public void Dispose()
    {
        if (retired) { return; }
        retired = true;
        main.UnbindSkillRuntimeSetupVoice(this);
        main.PrivacyClosureRequested -= PrivacyClosed;
        main.PropertyChanged -= MainChanged;
        Reset();
        status.Text = string.Empty;
    }
}
