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
    internal PrivateReviewView? PresentedView => view;
    internal void BindWorkbench(Func<Window> owner) => getWorkbench = owner;
    private CancellationTokenSource? lifetime;
    private bool disposed;
    private int operations;
    private Task work = Task.CompletedTask;
    internal Task Operation => work.WaitAsync(CancellationToken.None);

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
        var installed = ObserveRuntime();
        main.PublishCopilotAccount(status.State == ProviderSignInState.SignedIn,
            installed is { State: not CopilotRuntimeState.Ready } ? status.Message + " " + installed.Message : status.Message);
    }

    private CopilotRuntimeStatus? ObserveRuntime()
    {
        try { return runtime?.Observe(); }
        catch (ObjectDisposedException) { return null; }
    }

    private void OnRequested(object? sender, EventArgs args)
    {
        if (disposed || !main.CanRevealPrivatePresentation || Volatile.Read(ref operations) != 0) { return; }
        if (view is not null) { view.Activate(); return; }
        var eligible = main.CaptureHandoffPresentationEligibility();
        var cancellation = lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(20));
        var current = accounts.ReadStatus();
        PrivateReviewView? opened = null;
        bool OriginalLive() => !disposed && ReferenceEquals(view, opened) && main.CanRevealPrivatePresentation && eligible();
        bool Live() => OriginalLive() && opened?.IsPresented == true;
        var signedIn = current.State == ProviderSignInState.SignedIn;
        var panel = signedIn ? CreateSignOut(Live, cancellation.Token) : CreateSignIn(current, Live, cancellation.Token);
        var owner = getWorkbench?.Invoke() ?? new Window { Width = 650, Height = 420 };
        opened = new(owner, new ScrollViewer { Content = panel }, OriginalLive);
        view = opened;
        opened.Closed += (_, _) => { if (ReferenceEquals(view, opened)) { Close(); } };
        opened.Show(signedIn ? "Sign out of GitHub Copilot" : "Sign in with GitHub");
    }

    private StackPanel CreateSignIn(ProviderSignInStatus current, Func<bool> live, CancellationToken token)
    {
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var code = new SelectableTextBlock { FontSize = 28, FontWeight = Avalonia.Media.FontWeight.SemiBold, IsVisible = false };
        var openGitHub = new Button { Content = "Open GitHub to enter the code", IsVisible = false, IsEnabled = browser is not null };
        var signIn = new Button { Content = "Sign in with GitHub" };
        var checkAgain = new Button { Content = "Check again" };
        CopilotSignInCode? pending = null;
        void Refresh()
        {
            var installed = ObserveRuntime();
            var ready = accounts.HasRegistration && installed is null or { State: CopilotRuntimeState.Ready };
            signIn.IsEnabled = ready && current.State != ProviderSignInState.Unavailable;
            checkAgain.IsVisible = installed is { State: not CopilotRuntimeState.Ready };
            status.Text = !accounts.HasRegistration || current.State == ProviderSignInState.Unavailable ? current.Message
                : installed is { State: not CopilotRuntimeState.Ready } ? installed.Message
                : current.State == ProviderSignInState.SignInAgain ? current.Message : "";
        }
        checkAgain.Click += (_, _) => { if (live()) { Refresh(); } };
        openGitHub.Command = new AsyncCommand(async () =>
        {
            if (pending is null || !live()) { return; }
            var outcome = await browser!.LaunchAsync(ExternalBrowserDestination.Validate(pending.VerificationUri.AbsoluteUri)!, live, token);
            if (outcome != ExternalBrowserLaunchOutcome.Accepted && live())
            { status.Text = "Kora couldn't open your browser. Go to " + pending.VerificationUri.AbsoluteUri + " and enter the code."; }
        }, Failure);
        signIn.Command = new AsyncCommand(async () =>
        {
            if (!live() || !signIn.IsEnabled) { return; }
            signIn.IsEnabled = false;
            Interlocked.Increment(ref operations);
            try
            {
                status.Text = "Requesting a sign-in code from GitHub…";
                var requesting = admission.RunObservedAsync(RequestOrigin.LocalUi, live, ct => accounts.BeginSignInAsync(live, ct),
                    (_, _, result) => result, token);
                work = requesting;
#pragma warning disable VSTHRD003 // Join this controller's owned native sign-in operation.
                pending = await requesting;
#pragma warning restore VSTHRD003
                if (!live()) { return; }
                code.Text = pending.UserCode;
                code.IsVisible = openGitHub.IsVisible = true;
                status.Text = "Enter this code at " + pending.VerificationUri.AbsoluteUri + " and approve Kora. The code expires at "
                    + pending.ExpiresAt.ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture) + ". Waiting for GitHub…";
                var completing = admission.RunObservedAsync(RequestOrigin.LocalUi, live, async ct =>
                { await accounts.CompleteSignInAsync(pending, live, ct).ConfigureAwait(false); return true; },
                    (_, _, result) => result, token);
                work = completing;
#pragma warning disable VSTHRD003 // Join this controller's owned native sign-in operation.
                await completing;
#pragma warning restore VSTHRD003
                if (live())
                {
                    code.IsVisible = openGitHub.IsVisible = false;
                    status.Text = accounts.ReadStatus().Message + " Choose a Copilot model under Default service and model.";
                }
            }
            finally
            {
                pending = null;
                Interlocked.Decrement(ref operations);
                if (live()) { signIn.IsEnabled = true; }
            }
        }, Failure);
        void Failure(Exception exception)
        {
            SetupFailed(logger, exception.GetType().Name);
            if (!live()) { return; }
            code.IsVisible = openGitHub.IsVisible = false;
            status.Text = exception switch
            {
                ProviderSignInRejectedException rejected => rejected.Message + " Nothing was saved.",
                TimeoutException => "The code expired. Select Sign in with GitHub to get a new code. Nothing was saved.",
                IOException => "Windows Credential Manager couldn't save the sign-in. Nothing was saved.",
                _ => "Kora couldn't finish signing in to GitHub Copilot. Nothing was saved. Check your connection and try again.",
            };
        }
        Refresh();
        return new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12, Orientation = Orientation.Vertical,
            Children =
            {
                new TextBlock
                {
                    Text = "Kora signs in to GitHub with its registered GitHub App and uses your GitHub Copilot plan; usage counts "
                        + "toward that plan. Kora saves the sign-in in Windows Credential Manager for your Windows account and renews it automatically.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                signIn, code, openGitHub, checkAgain, status,
            },
        };
    }

    private StackPanel CreateSignOut(Func<bool> live, CancellationToken token)
    {
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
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
                status.Text = "Kora couldn't finish signing out. Copilot use has stopped; the saved sign-in may still be on this computer. Try again.";
            }
        };
        var authorizations = new Button { Content = "Open GitHub app authorizations", IsEnabled = browser is not null };
        authorizations.Command = new AsyncCommand(async () =>
        {
            var outcome = await browser!.LaunchAsync(ExternalBrowserDestination.Validate(AuthorizationsAddress)!, live, token);
            if (outcome != ExternalBrowserLaunchOutcome.Accepted && live())
            { status.Text = "Kora couldn't open your browser. Go to " + AuthorizationsAddress + "."; }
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
                status,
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
        var cancellation = lifetime;
        lifetime = null;
        try { cancellation?.Cancel(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetupFailed(logger, exception.GetType().Name);
            main.ReportHostInteractionFailure("Copilot sign-in cancellation reported a failure. Sign-in stays unavailable until its owned work ends.");
        }
        finally
        {
            cancellation?.Dispose();
            opened?.Dispose();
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
