using Avalonia;
using Avalonia.Controls;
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

/// <summary>Native-only Claude sign-in and sign-out; the API key never enters chat, voice, logs or audit.</summary>
internal sealed partial class ClaudeAccountWindowController : IDisposable
{
    /// <summary>The Claude Console API keys page (https://platform.claude.com/docs/en/get-api-key).</summary>
    internal const string ConsoleKeysAddress = "https://platform.claude.com/settings/keys";
    private readonly MainViewModel main;
    private readonly ClaudeAccountBroker accounts;
    private readonly AudioControlAdmission admission;
    private readonly ILogger<ClaudeAccountWindowController> logger;
    private readonly IExternalBrowserLauncher? browser;
    private Window? window;
    private PrivateReviewView? view;
    private Func<Window>? getWorkbench;
    internal PrivateReviewView? PresentedView => view;
    internal void BindWorkbench(Func<Window> owner) => getWorkbench = owner;
    private TextBox? credential;
    private CancellationTokenSource? lifetime;
    private Task work = Task.CompletedTask;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private Func<bool>? eligibility;
    private bool disposed;
    internal Window? PresentedWindow => window;
    internal Task Operation => work.WaitAsync(CancellationToken.None);

    internal ClaudeAccountWindowController(MainViewModel main, ClaudeAccountBroker accounts,
        AudioControlAdmission admission, ILogger<ClaudeAccountWindowController> logger, IExternalBrowserLauncher? browser = null)
    {
        this.main = main; this.accounts = accounts; this.admission = admission; this.logger = logger; this.browser = browser;
        main.ClaudeAccountSetupRequested += OnRequested;
        main.OpenClaudeSignIn = () => Open(signInOnly: true);
        main.PrivacyClosureRequested += OnPrivacyClosed;
        main.BindClaudeShutdown(StopAsync);
        accounts.StatusChanged += OnStatusChanged;
        timer.Tick += OnTick;
        PublishStatus();
    }

    private void OnStatusChanged(object? sender, EventArgs args) => Dispatcher.UIThread.Post(PublishStatus);

    private void PublishStatus()
    {
        if (disposed) { return; }
        PublishAccount(accounts.ReadStatus());
    }

    private void PublishAccount(ProviderSignInStatus status)
    {
        main.ClaudePickerAccount = status.State switch
        {
            ProviderSignInState.SignedOut => HostedModelAccount.SignedOut,
            ProviderSignInState.SignInAgain => HostedModelAccount.SignInAgain,
            ProviderSignInState.SignedIn => HostedModelAccount.SignedIn,
            _ => HostedModelAccount.Unavailable,
        };
        main.PublishClaudeAccount(status.State == ProviderSignInState.SignedIn, status.Message);
    }

    private void OnRequested(object? sender, EventArgs args) => Open(signInOnly: false);

    private bool Open(bool signInOnly)
    {
        if (disposed || !main.CanRevealPrivatePresentation || !work.IsCompleted) { return false; }
        if (view is not null)
        {
            if (signInOnly) { return false; }
            view.Activate();
            return true;
        }
        var current = accounts.ReadStatus();
        if (signInOnly && current.State is not (ProviderSignInState.SignedOut or ProviderSignInState.SignInAgain))
        { PublishAccount(current); return false; }
        var eligible = eligibility = main.CaptureHandoffPresentationEligibility();
        var cancellation = lifetime = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        PrivateReviewView? opened = null;
        bool OriginalLive() => !disposed && ReferenceEquals(view, opened) && main.CanRevealPrivatePresentation && eligible();
        bool Live() => OriginalLive() && opened?.IsPresented == true;
        var panel = current.State == ProviderSignInState.SignedIn
            ? CreateSignOut(status, Live)
            : CreateSignIn(current, status, Live, cancellation.Token);
        var owner = getWorkbench?.Invoke() ?? (window = new Window { Width = 680, Height = 380 });
        opened = new(owner, new ScrollViewer { Content = panel }, OriginalLive);
        view = opened;
        opened.Closed += (_, _) => { if (ReferenceEquals(view, opened)) { Close(); } };
        opened.Show(current.State == ProviderSignInState.SignedIn ? "Sign out of Claude" : "Sign in to Claude");
        timer.Start();
        return true;
    }

    private StackPanel CreateSignIn(ProviderSignInStatus current, TextBlock status, Func<bool> live, CancellationToken token)
    {
        var statusFeedback = new Kora.Controls.FeedbackActionsView { Model = main };
        var secret = credential = new TextBox
        { PlaceholderText = "Claude API key", PasswordChar = '*', MaxLength = 1024, Name = "ClaudeCredential" };
        status.Text = current.State is ProviderSignInState.SignInAgain or ProviderSignInState.Unavailable ? current.Message : "";
        var console = new Button { Content = "Open the Claude Console API keys page", IsEnabled = browser is not null };
        console.Command = new AsyncCommand(async () =>
        {
            var outcome = await browser!.LaunchAsync(ExternalBrowserDestination.Validate(ConsoleKeysAddress)!, live, token);
            if (outcome != ExternalBrowserLaunchOutcome.Accepted && live())
            { status.Text = $"{AssistantNameDisplay.Current.Name} couldn't open your browser. Go to " + ConsoleKeysAddress + " to create a key."; }
        }, Failure);
        var signIn = new Button { Content = "Sign in" };
        var available = current.State != ProviderSignInState.Unavailable;
        secret.IsEnabled = signIn.IsEnabled = available;
        signIn.Command = new AsyncCommand(async () =>
        {
            if (!live() || !available) { return; }
            var entered = secret.Text ?? string.Empty;
            secret.Text = string.Empty;
            if (string.IsNullOrWhiteSpace(entered)) { status.Text = "Paste your Claude API key first."; return; }
            signIn.IsEnabled = secret.IsEnabled = false;
            status.Text = "Checking the key with Anthropic…";
            try
            {
                work = admission.RunObservedAsync(RequestOrigin.LocalUi, live, async ct =>
                { await accounts.SignInAsync(entered, live, ct).ConfigureAwait(false); return true; },
                    (_, _, result) => result, token);
#pragma warning disable VSTHRD003 // Join this controller's owned native sign-in operation.
                await work;
#pragma warning restore VSTHRD003
                if (live())
                {
                    statusFeedback.SetStatusFeedback(status,
                        "Signed in to Claude. Choose Claude under For new chats or pick a Claude model in a chat.",
                        [new(ResponseActionKind.OpenSettings, "Open Models", "settings.providers")], live);
                }
            }
            finally
            {
                entered = string.Empty;
                if (live()) { signIn.IsEnabled = secret.IsEnabled = available; }
            }
        }, Failure);
        void Failure(Exception exception)
        {
            SetupFailed(logger, exception.GetType().Name);
            if (!live()) { return; }
            status.Text = exception switch
            {
                ProviderSignInRejectedException => "Anthropic didn't accept this API key. Check that you copied the whole key, or create a new one. Nothing was saved.",
                IOException => "Windows Credential Manager couldn't save the key. Nothing was saved.",
                _ => $"{AssistantNameDisplay.Current.Name} could not verify this key with Anthropic. The cause is unknown. Nothing was saved. Check the key in the Claude Console before starting a new sign-in.",
            };
        }
        return new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Create an API key in the Claude Console, then paste it here. Kora checks the key with Anthropic and saves it in "
                        + "Windows Credential Manager for your Windows account. Claude usage is billed to the key's Console organization.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                console, secret, signIn, status, statusFeedback,
            },
        };
    }

    private StackPanel CreateSignOut(TextBlock status, Func<bool> live)
    {
        var statusFeedback = new Kora.Controls.FeedbackActionsView { Model = main };
        var signOut = new Button { Content = "Sign out" };
        signOut.Click += (_, _) =>
        {
            if (!live()) { main.ReportHostInteractionFailure("The Claude sign-out controls closed. Nothing was removed."); return; }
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
                        $"{AssistantNameDisplay.Current.Name} could not confirm sign-out. Claude use has stopped, but the saved key may still be on this computer. Check the Claude account status before another sign-out.",
                        [new(ResponseActionKind.OpenSettings, "Open Models", "settings.providers")], live);
                }
            }
        };
        var cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => Close();
        return new StackPanel
        {
            Margin = new Thickness(16), Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Signing out deletes the saved Claude API key from this computer and stops Claude use in every session until you "
                        + "sign in again. The key itself stays valid; delete it in the Claude Console if you no longer need it.",
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                },
                new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { signOut, cancel } },
                status, statusFeedback,
            },
        };
    }

    private void OnPrivacyClosed(object? sender, EventArgs args) { accounts.Revoke(); Close(); }

    private void OnTick(object? sender, EventArgs args)
    {
        if (eligibility?.Invoke() != true || !main.CanRevealPrivatePresentation || lifetime?.IsCancellationRequested != false)
        { OnPrivacyClosed(null, EventArgs.Empty); }
    }

    private void Close()
    {
        timer.Stop(); eligibility = null;
        var opened = view; view = null; window = null;
        if (credential is not null) { credential.Text = string.Empty; credential = null; }
        var cancellation = lifetime; lifetime = null;
        try { cancellation?.Cancel(); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { SetupFailed(logger, exception.GetType().Name); main.ReportHostInteractionFailure("Claude sign-in", "The requested operation failed or could not be confirmed. The cause is unknown. Inspect the affected item and any attempted destination before another request; completion or undo is not confirmed."); }
        finally
        {
            cancellation?.Dispose();
            opened?.Dispose();
        }
    }

    private async Task<bool> StopAsync()
    {
        accounts.Revoke(); Close();
        try { await work.WaitAsync(CancellationToken.None); }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        { SetupFailed(logger, exception.GetType().Name); }
        return accounts.IsQuiescent && work.IsCompleted;
    }

    public void Dispose()
    {
        if (disposed) { return; }
        disposed = true;
        main.ClaudeAccountSetupRequested -= OnRequested;
        main.OpenClaudeSignIn = null;
        main.PrivacyClosureRequested -= OnPrivacyClosed;
        accounts.StatusChanged -= OnStatusChanged;
        OnPrivacyClosed(null, EventArgs.Empty);
        timer.Tick -= OnTick;
    }
}
