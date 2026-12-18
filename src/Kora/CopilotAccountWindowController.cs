using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.ViewModels;
using Kora.Application.Voice;
using Kora.Core.Hosting;
using Kora.Core.Network.ExternalBrowser;
using Kora.Windows.Dependencies;
using Microsoft.Extensions.Logging;

namespace Kora;

/// <summary>Native-only GitHub Copilot sign-in (device flow) and sign-out; tokens never enter chat, voice, logs or audit.</summary>
internal sealed partial class CopilotAccountWindowController : IDisposable
{
    internal const string AuthorizationsAddress = "https://github.com/settings/apps/authorizations";
    private readonly MainViewModel main;
    private readonly CopilotAccountBroker accounts;
    private readonly AudioControlAdmission admission;
    private readonly ILogger<CopilotAccountWindowController> logger;
    private readonly CopilotRuntimeLocator? runtime;
    private readonly IExternalBrowserLauncher? browser;
    private PrivateReviewView? view;
    private Func<Window>? getWorkbench;
    private Func<SettingsView?>? getSettings;
    private SettingsView? inlineSettings;
    private StackPanel? inlinePanel;
    internal PrivateReviewView? PresentedView => view;
    internal StackPanel? PresentedInline => inlinePanel;
    internal void BindWorkbench(Func<Window> owner) => getWorkbench = owner;
    internal void BindSettingsHost(Func<SettingsView?> current) => getSettings = current;
    private CancellationTokenSource? lifetime;
    private bool disposed;
    private int operations;
    private Task work = Task.CompletedTask;
    private Task runtimeObservation = Task.CompletedTask;
    private int runtimeObservationSequence;
    internal Task Operation => work.WaitAsync(CancellationToken.None);
    internal Task RuntimeObservation => runtimeObservation.WaitAsync(CancellationToken.None);

    internal CopilotAccountWindowController(MainViewModel main, CopilotAccountBroker accounts,
        AudioControlAdmission admission, ILogger<CopilotAccountWindowController> logger,
        CopilotRuntimeLocator? runtime = null, IExternalBrowserLauncher? browser = null)
    {
        this.main = main; this.accounts = accounts; this.admission = admission; this.logger = logger;
        this.runtime = runtime; this.browser = browser;
        main.CopilotAccountSetupRequested += OnRequested;
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.BindCopilotSetupQuiescence(() => Volatile.Read(ref operations) == 0 && accounts.IsQuiescent);
        accounts.StatusChanged += OnStatusChanged;
        PublishStatus();
    }

    private void OnStatusChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(PublishStatus);

    private void PublishStatus()
    {
        if (disposed) { return; }
        var status = accounts.ReadStatus();
        main.PublishCopilotAccount(status.State == ProviderSignInState.SignedIn, status.Message,
            status.State is ProviderSignInState.SignInAgain or ProviderSignInState.Unavailable);
        if (runtime is not null) { runtimeObservation = ObserveRuntimeInBackgroundAsync(++runtimeObservationSequence); }
    }

    // Verifying the CLI signature takes most of a second, so the UI thread keeps the unobserved "checking" state
    // until it finishes. Running Copilot still verifies through the locator itself, and sign-in rechecks it.
    private async Task ObserveRuntimeInBackgroundAsync(int sequence)
    {
        CopilotRuntimeStatus observed;
        try { observed = await Task.Run(runtime!.Observe).ConfigureAwait(true); }
        catch (ObjectDisposedException) { return; }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetupFailed(logger, exception.GetType().Name);
            return;
        }
        if (disposed || sequence != runtimeObservationSequence) { return; }
        main.ApplyCopilotCliStatus(CopilotCliSetupService.Describe(observed));
    }

    private CopilotRuntimeStatus? ObserveRuntime()
    {
        CopilotRuntimeStatus? observed;
        try { observed = runtime?.Observe(); }
        catch (ObjectDisposedException) { return null; }
        runtimeObservationSequence++;
        if (observed is not null) { main.ApplyCopilotCliStatus(CopilotCliSetupService.Describe(observed)); }
        return observed;
    }

    private void OnRequested(object? sender, EventArgs args)
    {
        if (disposed || !main.CanRevealPrivatePresentation || Volatile.Read(ref operations) != 0) { return; }
        if (view is not null) { view.Activate(); return; }
        // A finished inline panel (success, failure or sign-out prompt) is replaced by the new request.
        Close();
        var eligible = main.CaptureHandoffPresentationEligibility();
        var cancellation = lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        var current = accounts.ReadStatus();
        var signedIn = current.State == ProviderSignInState.SignedIn;
        Action start = static () => { };
        if (getSettings?.Invoke() is { IsNativePresented: true, CopilotSignInPanel: { IsEffectivelyVisible: true } host } settings)
        {
            StackPanel? shown = null;
            bool InlineLive() => !disposed && ReferenceEquals(inlinePanel, shown) && main.CanRevealPrivatePresentation
                && eligible() && settings.IsNativePresented;
            shown = signedIn ? CreateSignOut(InlineLive, cancellation.Token) : CreateSignIn(current, InlineLive, cancellation.Token, out start);
            shown.Margin = default;
            inlinePanel = shown;
            inlineSettings = settings;
            settings.PresentationChanged += OnInlineHostChanged;
            host.Children.Add(shown);
            shown.BringIntoView();
            // Choosing Sign in with GitHub is the request; the device flow starts once the panel is laid out.
            Dispatcher.UIThread.Post(start);
            return;
        }
        PrivateReviewView? opened = null;
        bool OriginalLive() => !disposed && ReferenceEquals(view, opened) && main.CanRevealPrivatePresentation && eligible();
        bool Live() => OriginalLive() && opened?.IsPresented == true;
        var panel = signedIn ? CreateSignOut(Live, cancellation.Token) : CreateSignIn(current, Live, cancellation.Token, out start);
        var owner = getWorkbench?.Invoke() ?? new Window { Width = 650, Height = 420 };
        opened = new(owner, new ScrollViewer { Content = panel }, OriginalLive);
        view = opened;
        opened.Closed += (_, _) => { if (ReferenceEquals(view, opened)) { Close(); } };
        opened.Show(signedIn ? "Sign out of GitHub Copilot" : "Sign in with GitHub");
        Dispatcher.UIThread.Post(start);
    }

    private void OnInlineHostChanged(object? sender, EventArgs args)
    {
        if (ReferenceEquals(sender, inlineSettings) && inlineSettings is { IsNativePresented: false }) { Close(); }
    }

    private StackPanel CreateSignIn(ProviderSignInStatus current, Func<bool> live, CancellationToken token, out Action start)
    {
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var statusFeedback = new Kora.Controls.FeedbackActionsView { Model = main };
        var code = new SelectableTextBlock { FontSize = 28, FontWeight = Avalonia.Media.FontWeight.SemiBold, IsVisible = false };
        Avalonia.Automation.AutomationProperties.SetName(code, "GitHub sign-in code");
        var copyCode = new Button { Content = "Copy code" };
        var openGitHub = new Button { Content = "Open GitHub", IsEnabled = browser is not null };
        var codeActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false, Children = { copyCode, openGitHub } };
        var checkAgain = new Button { Content = "Check again" };
        CopilotSignInCode? pending = null;
        var ready = false;
        var running = false;
        var approved = false;
        bool Refresh()
        {
            var installed = ObserveRuntime();
            ready = accounts.HasRegistration && installed is null or { State: CopilotRuntimeState.Ready }
                && current.State != ProviderSignInState.Unavailable;
            checkAgain.IsVisible = installed is { State: not CopilotRuntimeState.Ready };
            status.Text = !accounts.HasRegistration || current.State == ProviderSignInState.Unavailable ? current.Message
                : installed is { State: not CopilotRuntimeState.Ready } ? installed.Message : "";
            return ready;
        }
        void Failure(Exception exception)
        {
            SetupFailed(logger, exception.GetType().Name);
            // A closed or withdrawn sign-in isn't a failed step; the steps return to waiting for the user.
            if (!live()) { main.PublishCopilotSignInPhase(CopilotSignInPhase.Idle); return; }
            main.PublishCopilotSignInPhase(approved ? CopilotSignInPhase.FinishFailed : CopilotSignInPhase.SignInFailed);
            code.IsVisible = codeActions.IsVisible = false;
            const string again = " Nothing was saved. To start again, select Sign in with GitHub.";
            var message = exception switch
            {
                ProviderSignInRejectedException rejected => rejected.Message + again,
                TimeoutException => "The code expired." + again,
                IOException => "Windows Credential Manager couldn't save the sign-in." + again,
                _ when approved => "GitHub approved the registered Kora GitHub App, but the GitHub Copilot CLI couldn't finish setup." + again,
                _ => $"{AssistantNameDisplay.Current.Name} could not finish signing in to GitHub Copilot. The cause is unknown. Nothing was saved. Check the account status before starting a new Sign in with GitHub.",
            };
            status.Text = message;
            if (exception is not ProviderSignInRejectedException and not TimeoutException and not IOException)
            {
                statusFeedback.SetStatusFeedback(status, message,
                    [new(ResponseActionKind.OpenSettings, "Open Providers", "settings.providers")], live);
            }
        }
        var signIn = new AsyncCommand(async () =>
        {
            if (!live() || !ready || running) { return; }
            running = true;
            approved = false;
            Interlocked.Increment(ref operations);
            main.PublishCopilotSignInPhase(CopilotSignInPhase.WaitingForApproval);
            try
            {
                status.Text = "Getting a code from GitHub…";
                var requesting = admission.RunObservedAsync(RequestOrigin.LocalUi, live, ct => accounts.BeginSignInAsync(live, ct),
                    (_, _, result) => result, token);
                work = requesting;
#pragma warning disable VSTHRD003 // Join this controller's owned native sign-in operation.
                pending = await requesting;
#pragma warning restore VSTHRD003
                if (!live()) { return; }
                code.Text = pending.UserCode;
                code.IsVisible = codeActions.IsVisible = true;
                var copied = await TryCopyAsync(code, pending.UserCode, live);
                var opened = live() && await TryOpenAsync(pending, live, token);
                if (!live()) { return; }
                var expires = " It expires at " + pending.ExpiresAt.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture) + ".";
                var address = pending.VerificationUri.AbsoluteUri;
                status.Text = (copied, opened) switch
                {
                    (true, true) => "Code copied. Paste it on the GitHub page that opened, then approve the registered Kora GitHub App.",
                    (true, false) => "Code copied. Go to " + address + ", paste it, then approve the registered Kora GitHub App.",
                    (false, true) => "Enter this code on the GitHub page that opened, then approve the registered Kora GitHub App.",
                    _ => "Go to " + address + ", enter this code, then approve the registered Kora GitHub App.",
                } + expires;
                void Approved() => Dispatcher.UIThread.Post(() =>
                {
                    if (!live()) { return; }
                    approved = true;
                    code.IsVisible = codeActions.IsVisible = false;
                    status.Text = "GitHub approved the registered Kora GitHub App. Finishing setup…";
                    main.PublishCopilotSignInPhase(CopilotSignInPhase.Finishing);
                });
                var completing = admission.RunObservedAsync(RequestOrigin.LocalUi, live, async ct =>
                { await accounts.CompleteSignInAsync(pending, live, ct, Approved).ConfigureAwait(false); return true; },
                    (_, _, result) => result, token);
                work = completing;
#pragma warning disable VSTHRD003 // Join this controller's owned native sign-in operation.
                await completing;
#pragma warning restore VSTHRD003
                main.PublishCopilotSignInPhase(CopilotSignInPhase.Idle);
                if (live())
                {
                    code.IsVisible = codeActions.IsVisible = false;
                    status.Text = "Choose a Copilot model under Default service and model.";
                }
            }
            finally
            {
                pending = null;
                running = false;
                Interlocked.Decrement(ref operations);
            }
        }, Failure);
        void Start() { if (live() && ready) { signIn.Execute(null); } }
        checkAgain.Click += (_, _) => { if (live() && Refresh()) { Start(); } };
        copyCode.Command = new AsyncCommand(async () =>
        {
            if (pending is null || !live()) { return; }
            status.Text = await TryCopyAsync(code, pending.UserCode, live)
                ? "Code copied. Paste it on the GitHub page, then approve the registered Kora GitHub App."
                : $"{AssistantNameDisplay.Current.Name} couldn't copy the code. Select it and copy it, then enter it at " + pending.VerificationUri.AbsoluteUri + ".";
        }, Failure);
        openGitHub.Command = new AsyncCommand(async () =>
        {
            if (pending is null || !live()) { return; }
            if (!await TryOpenAsync(pending, live, token) && live())
            { status.Text = $"{AssistantNameDisplay.Current.Name} couldn't open your browser. Go to " + pending.VerificationUri.AbsoluteUri + " and enter the code."; }
        }, Failure);
        Refresh();
        start = Start;
        return new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12, Orientation = Orientation.Vertical,
            Children = { status, statusFeedback, code, codeActions, checkAgain },
        };
    }

    // The device code is short-lived and works only after the user approves it in their own signed-in browser.
    private async Task<bool> TryCopyAsync(Control anchor, string text, Func<bool> live)
    {
        if (!live() || TopLevel.GetTopLevel(anchor)?.Clipboard is not { } clipboard) { return false; }
        try
        {
            await NativeDetailClipboard.WriteDataAsync(clipboard.SetDataAsync, text, null);
            return live();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetupFailed(logger, exception.GetType().Name);
            return false;
        }
    }

    private async Task<bool> TryOpenAsync(CopilotSignInCode pending, Func<bool> live, CancellationToken token)
    {
        if (browser is null || ExternalBrowserDestination.Validate(pending.VerificationUri.AbsoluteUri) is not { } destination) { return false; }
        try { return await browser.LaunchAsync(destination, live, token) == ExternalBrowserLaunchOutcome.Accepted; }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
        {
            SetupFailed(logger, exception.GetType().Name);
            return false;
        }
    }

    private StackPanel CreateSignOut(Func<bool> live, CancellationToken token)
    {
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var statusFeedback = new Kora.Controls.FeedbackActionsView { Model = main };
        var signOut = new Button { Content = "Sign out" };
        signOut.Click += (_, _) =>
        {
            if (!live()) { main.ReportHostInteractionFailure("The GitHub Copilot sign-out controls closed. Nothing was removed."); return; }
            try
            {
                HostRequestRunner.Run(RequestOrigin.LocalUi, accounts.SignOut);
                Close();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                SetupFailed(logger, exception.GetType().Name);
                if (live())
                {
                    statusFeedback.SetStatusFeedback(status,
                        $"{AssistantNameDisplay.Current.Name} could not confirm sign-out. Copilot use has stopped, but the saved sign-in may still be on this computer. Check the Copilot account status before another sign-out.",
                        [new(ResponseActionKind.OpenSettings, "Open Providers", "settings.providers")], live);
                }
            }
        };
        var authorizations = new Button { Content = "Open GitHub app authorizations", IsEnabled = browser is not null };
        authorizations.Command = new AsyncCommand(async () =>
        {
            var outcome = await browser!.LaunchAsync(ExternalBrowserDestination.Validate(AuthorizationsAddress)!, live, token);
            if (outcome != ExternalBrowserLaunchOutcome.Accepted && live())
            { status.Text = $"{AssistantNameDisplay.Current.Name} couldn't open your browser. Go to " + AuthorizationsAddress + "."; }
        }, exception => SetupFailed(logger, exception.GetType().Name));
        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => Close();
        return new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = accounts.ReadStatus().Message + " Signing out deletes the saved GitHub sign-in from this computer and stops "
                        + "Copilot use in every session until you sign in again. To also revoke Kora's access in GitHub, open your GitHub app authorizations.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { signOut, authorizations, cancel } },
                status, statusFeedback,
            },
        };
    }

    private void OnPrivacyClosed(object? sender, EventArgs args)
    {
        accounts.Revoke();
        Close();
    }

    private void Close()
    {
        var opened = view;
        view = null;
        var inline = inlinePanel;
        inlinePanel = null;
        if (inlineSettings is { } settings) { settings.PresentationChanged -= OnInlineHostChanged; }
        inlineSettings = null;
        var cancellation = lifetime;
        lifetime = null;
        try { cancellation?.Cancel(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetupFailed(logger, exception.GetType().Name);
            main.ReportHostInteractionFailure($"{AssistantNameDisplay.Current.Name} couldn't confirm Copilot sign-in stopped. Sign-in stays unavailable until it finishes stopping.");
        }
        finally
        {
            cancellation?.Dispose();
            opened?.Dispose();
            if (inline?.Parent is Panel parent) { parent.Children.Remove(inline); }
        }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.CopilotAccountSetupRequested -= OnRequested;
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        accounts.StatusChanged -= OnStatusChanged;
        OnPrivacyClosed(null, EventArgs.Empty);
    }
}
