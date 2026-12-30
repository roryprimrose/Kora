using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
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
    private readonly MainViewModel main;
    private readonly CopilotAccountBroker accounts;
    private readonly AudioControlAdmission admission;
    private readonly ILogger<CopilotAccountWindowController> logger;
    private readonly CopilotRuntimeLocator? runtime;
    private readonly IExternalBrowserLauncher? browser;
    private Func<SettingsView?>? getSettings;
    private SettingsView? inlineSettings;
    private StackPanel? inlinePanel;
    private CopilotAccountBroker.SavedGrant? presentedGrant;
    internal StackPanel? PresentedInline => inlinePanel;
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
        main.OpenCopilotSignInSettings = () => OpenSettings(signInOnly: true);
        main.CopilotSettingsActionRequested += OnSettingsAction;
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.BindCopilotSetupQuiescence(() => Volatile.Read(ref operations) == 0 && accounts.IsQuiescent);
        accounts.StatusChanged += OnStatusChanged;
        PublishStatus();
    }

    private void OnStatusChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(PublishStatus);

    private void PublishStatus()
    {
        if (disposed) { return; }
        var status = accounts.ReadStatus(out var grant);
        if (!ReferenceEquals(grant, presentedGrant) && grant?.RenewalRefused == true) { Close(); }
        presentedGrant = grant;
        main.CopilotPickerAccount = status.State switch
        {
            ProviderSignInState.SignedOut => HostedModelAccount.SignedOut,
            ProviderSignInState.SignInAgain => HostedModelAccount.SignInAgain,
            ProviderSignInState.SignedIn when grant?.RenewalRefused == true => HostedModelAccount.SignInAgain,
            ProviderSignInState.SignedIn => HostedModelAccount.SignedIn,
            _ => HostedModelAccount.Unavailable,
        };
        main.PublishCopilotAccount(status.State == ProviderSignInState.SignedIn, status.Message,
            status.State is ProviderSignInState.SignInAgain or ProviderSignInState.Unavailable, grant?.RenewalRefused == true);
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

    private void OnRequested(object? sender, EventArgs args) => OpenSettings(signInOnly: false);

    private bool OpenSettings(bool signInOnly)
    {
        // Commands can navigate here, but only the original Settings click can act on the account.
        if (disposed || !main.CanRevealPrivatePresentation || Interlocked.CompareExchange(ref operations, 1, 0) != 0) { return false; }
        try
        {
            if (signInOnly)
            {
                var status = accounts.ReadStatus(out var grant);
                if (!ReferenceEquals(grant, presentedGrant) || main.IsCopilotSignInActive
                    || status.State is not (ProviderSignInState.SignedOut or ProviderSignInState.SignInAgain)
                        && grant?.RenewalRefused != true)
                { PublishStatus(); return false; }
            }
            if (getSettings?.Invoke() is not { IsNativePresented: true }) { main.ShowSettings(); }
            var settings = getSettings?.Invoke();
            settings?.ShowCopilotAccount();
            if (settings is { IsNativePresented: true, CopilotSignInPanel.IsEffectivelyVisible: true }) { return true; }
            main.ReportHostInteractionFailure("GitHub Copilot couldn't open. Choose Models > GitHub Copilot in the unlocked Settings window.");
            return false;
        }
        finally { Interlocked.Decrement(ref operations); }
    }

    private void OnSettingsAction(Func<bool> current)
    {
        if (disposed || Interlocked.CompareExchange(ref operations, 1, 0) != 0) { return; }
        var signOut = main.CanSignOutOfCopilot;
        var reviewed = presentedGrant;
        try
        {
            if (getSettings?.Invoke() is not { IsNativePresented: true, CopilotSignInPanel: { IsEffectivelyVisible: true } host } settings)
            { main.ReportHostInteractionFailure("Open GitHub Copilot under Models in the unlocked Settings window."); return; }
            var eligible = main.CaptureHandoffPresentationEligibility();
            bool ActionCurrent() => current() && !disposed && eligible() && main.CanRevealPrivatePresentation
                && settings.IsNativePresented && ReferenceEquals(getSettings?.Invoke(), settings)
                && !main.IsCopilotSignInActive && main.CanChangeProviderProfile && main.IsCopilotAccountActionAvailable
                && main.CanSignOutOfCopilot == signOut && ReferenceEquals(reviewed, presentedGrant);
            var status = accounts.ReadStatus(out var grant);
            if (!ActionCurrent() || !ReferenceEquals(reviewed, grant) || (grant is not null) != main.IsCopilotSignedIn)
            {
                PublishStatus();
                main.ReportHostInteractionFailure("GitHub sign-in changed. Check GitHub Copilot under Models before continuing.");
                return;
            }
            Close();
            if (signOut)
            {
                HostRequestRunner.Run(RequestOrigin.LocalUi, accounts.PrepareSignOut(grant!, ActionCurrent));
                PublishStatus();
                return;
            }
            if (!accounts.HasRegistration || status.State == ProviderSignInState.Unavailable)
            { main.ReportHostInteractionFailure(status.Message); return; }
            if (runtime is not null && ObserveRuntime() is not { State: CopilotRuntimeState.Ready })
            { main.ReportHostInteractionFailure("GitHub sign-in needs the Copilot CLI. Check GitHub Copilot under Models."); return; }
            if (grant is not null)
            {
                // The native sign-in click retires only the exact grant whose renewal was refused.
                bool CanRetire() => ActionCurrent() && grant.RenewalRefused && main.HasCopilotAccessIssue;
                HostRequestRunner.Run(RequestOrigin.LocalUi, accounts.PrepareSignOut(grant, CanRetire));
                if (accounts.ReadStatus().State != ProviderSignInState.SignedOut || !main.HostedModelsEnabled)
                { throw new InvalidOperationException("The previous GitHub sign-in could not be cleared for a new sign-in."); }
            }
            if (!ActionCurrent())
            { main.ReportHostInteractionFailure("GitHub sign-in changed. Check GitHub Copilot under Models before continuing."); return; }
            var cancellation = lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(20));
            StackPanel? shown = null;
            bool InlineLive() => !disposed && ReferenceEquals(inlinePanel, shown) && main.CanRevealPrivatePresentation
                && eligible() && settings.IsNativePresented && (grant is null || main.HostedModelsEnabled);
            shown = CreateSignIn(InlineLive, cancellation.Token, out var start);
            inlinePanel = shown;
            inlineSettings = settings;
            settings.PresentationChanged += OnInlineHostChanged;
            host.Children.Add(shown);
            shown.BringIntoView();
            if (InlineLive() && ActionCurrent()) { start(); }
            else { Close(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetupFailed(logger, exception.GetType().Name);
            Close();
            PublishStatus();
            main.ReportHostInteractionFailure(signOut
                ? "Kora couldn't confirm sign-out. Check the account under Models > GitHub Copilot."
                : "GitHub sign-in didn't start. Check GitHub Copilot under Models.");
        }
        finally { Interlocked.Decrement(ref operations); }
    }

    private void OnInlineHostChanged(object? sender, EventArgs args)
    {
        if (ReferenceEquals(sender, inlineSettings) && inlineSettings is { IsNativePresented: false }) { Close(); }
    }

    private StackPanel CreateSignIn(Func<bool> live, CancellationToken token, out Action start)
    {
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var statusFeedback = new Kora.Controls.FeedbackActionsView { Model = main };
        var code = new SelectableTextBlock { [!TextBlock.FontSizeProperty] = DesktopTypography.Size(28), FontWeight = Avalonia.Media.FontWeight.SemiBold, IsVisible = false };
        Avalonia.Automation.AutomationProperties.SetName(code, "GitHub sign-in code");
        var copyCode = new Button { Content = "Copy code" };
        var openGitHub = new Button { Content = "Open GitHub", IsEnabled = browser is not null };
        var codeActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false, Children = { copyCode, openGitHub } };
        CopilotSignInCode? pending = null;
        var approved = false;
        void ClearCode()
        {
            pending = null;
            code.Text = string.Empty;
            code.IsVisible = codeActions.IsVisible = false;
        }
        void Failure(Exception exception)
        {
            SetupFailed(logger, exception.GetType().Name);
            if (!live()) { return; }
            if (!approved && (exception is TimeoutException || token.IsCancellationRequested))
            {
                main.PublishCopilotSignInPhase(CopilotSignInPhase.Idle);
                status.Text = "GitHub sign-in timed out. Select Sign in with GitHub to get a new code.";
                return;
            }
            main.PublishCopilotSignInPhase(approved ? CopilotSignInPhase.FinishFailed : CopilotSignInPhase.SignInFailed);
            const string again = " Nothing was saved. To start again, select Sign in with GitHub.";
            var message = exception switch
            {
                ProviderSignInRejectedException rejected => rejected.Message + again,
                IOException => "Windows Credential Manager couldn't save the sign-in." + again,
                _ when approved => "GitHub approved the registered Kora GitHub App, but the GitHub Copilot CLI couldn't finish setup." + again,
                _ => $"{AssistantNameDisplay.Current.Name} could not finish signing in to GitHub Copilot. The cause is unknown. Nothing was saved. Check the account status before starting a new Sign in with GitHub.",
            };
            status.Text = message;
            if (exception is not ProviderSignInRejectedException and not TimeoutException and not IOException)
            {
                statusFeedback.SetStatusFeedback(status, message,
                    [new(ResponseActionKind.OpenSettings, "Open Models", "settings.providers")], live);
            }
        }
        async Task SignInAsync()
        {
            Interlocked.Increment(ref operations);
            try
            {
                main.PublishCopilotSignInPhase(CopilotSignInPhase.WaitingForApproval);
                status.Text = "Getting a code from GitHub…";
                var requested = await admission.RunObservedAsync(RequestOrigin.LocalUi, live, ct => accounts.BeginSignInAsync(live, ct),
                    (_, _, result) => result, token);
                if (!live()) { return; }
                pending = requested;
                code.Text = requested.UserCode;
                code.IsVisible = codeActions.IsVisible = true;
                var copied = await TryCopyAsync(code, requested.UserCode, live);
                var opened = live() && await TryOpenAsync(requested, live, token);
                if (!live()) { return; }
                var expires = " It expires at " + LocalTimeDisplay.Format(requested.ExpiresAt) + ".";
                var address = requested.VerificationUri.AbsoluteUri;
                status.Text = (copied, opened) switch
                {
                    (true, true) => "Code copied. Paste it on the GitHub page that opened, then approve the registered Kora GitHub App.",
                    (true, false) => "Code copied. Go to " + address + ", paste it, then approve the registered Kora GitHub App.",
                    (false, true) => "Enter this code on the GitHub page that opened, then approve the registered Kora GitHub App.",
                    _ => "Go to " + address + ", enter this code, then approve the registered Kora GitHub App.",
                } + expires;
                void Approved() => Dispatcher.UIThread.Post(() =>
                {
                    if (!live() || !ReferenceEquals(pending, requested)) { return; }
                    approved = true;
                    ClearCode();
                    status.Text = "GitHub approved the registered Kora GitHub App. Finishing setup…";
                    main.PublishCopilotSignInPhase(CopilotSignInPhase.Finishing);
                });
                await admission.RunObservedAsync(RequestOrigin.LocalUi, live, async ct =>
                { await accounts.CompleteSignInAsync(requested, live, ct, Approved).ConfigureAwait(false); return true; },
                    (_, _, result) => result, token);
                if (live()) { Close(); }
            }
            finally
            {
                ClearCode();
                Interlocked.Decrement(ref operations);
                main.PublishCopilotSignInPhase(CopilotSignInPhase.Idle);
            }
        }
        var signIn = new AsyncCommand(() => work = SignInAsync(), Failure);
        copyCode.Command = new AsyncCommand(async () =>
        {
            if (pending is not { } active || !live()) { return; }
            var copied = await TryCopyAsync(code, active.UserCode, live);
            if (!live() || !ReferenceEquals(active, pending)) { return; }
            status.Text = copied
                ? "Code copied. Paste it on the GitHub page, then approve the registered Kora GitHub App."
                : $"{AssistantNameDisplay.Current.Name} couldn't copy the code. Select it and copy it, then enter it at " + active.VerificationUri.AbsoluteUri + ".";
        }, Failure);
        openGitHub.Command = new AsyncCommand(async () =>
        {
            if (pending is not { } active || !live()) { return; }
            bool Current() => live() && ReferenceEquals(active, pending);
            if (!await TryOpenAsync(active, Current, token) && Current())
            { status.Text = $"{AssistantNameDisplay.Current.Name} couldn't open your browser. Go to " + active.VerificationUri.AbsoluteUri + " and enter the code."; }
        }, Failure);
        start = () => signIn.Execute(null);
        return new StackPanel
        {
            Spacing = 12, Orientation = Orientation.Vertical,
            Children = { status, statusFeedback, code, codeActions },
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

    private void OnPrivacyClosed(object? sender, EventArgs args)
    {
        accounts.Revoke();
        Close();
    }

    private void Close()
    {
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
            if (inline?.Parent is Panel parent) { parent.Children.Remove(inline); }
        }
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.CopilotAccountSetupRequested -= OnRequested;
        main.OpenCopilotSignInSettings = null;
        main.CopilotSettingsActionRequested -= OnSettingsAction;
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        accounts.StatusChanged -= OnStatusChanged;
        OnPrivacyClosed(null, EventArgs.Empty);
    }
}
