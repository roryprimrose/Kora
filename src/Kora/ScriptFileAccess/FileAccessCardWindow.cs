using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Hosting;

namespace Kora.ScriptFileAccess;

/// <summary>
/// The native file-access card. No answer is preselected and every answer button stays disabled until the
/// card has been presented for the arming delay, so input that began before presentation cannot answer it.
/// </summary>
internal sealed class FileAccessCardWindow : Window
{
    private readonly FileAccessCardViewModel card;
    private readonly DispatcherTimer arming = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly RadioButton target = Radio("Scope: the requested item");
    private readonly RadioButton parent = Radio("Scope: the parent folder");
    private readonly RadioButton other = Radio("Scope: another folder chosen in the folder dialog");
    private readonly TextBlock explanation = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.OrangeRed };
    private readonly Button allowOnce;
    private readonly Button allowSession;
    private readonly Button allowAlways;
    private readonly Button neverAllow;
    private readonly Button deny;

    public FileAccessCardWindow() => throw new InvalidOperationException("A host-owned file-access card is required.");

    internal FileAccessCardWindow(FileAccessCardViewModel card)
    {
        this.card = card;
        Title = "Script file access";
        Width = 640;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        allowOnce = Answer("Allow once", FileAccessDecision.AllowOnce, "Allow for the rest of this script run only");
        allowSession = Answer("Allow this session", FileAccessDecision.AllowSession, "Allow for this Kora work session");
        allowAlways = Answer("Always allow", FileAccessDecision.AllowAlways, "Always allow until removed or the script changes");
        neverAllow = Answer("Never allow", FileAccessDecision.NeverAllow, "Never allow this script this access in the chosen scope");
        deny = Answer("Deny", FileAccessDecision.Deny, "Deny this request and do not ask again this session");
        target.Content = card.TargetScopeLabel;
        parent.Content = card.ParentScopeLabel;
        parent.IsEnabled = card.IsParentOffered;
        target.IsCheckedChanged += (_, _) => Choose(target, FileAccessScopeChoice.Target);
        parent.IsCheckedChanged += (_, _) => Choose(parent, FileAccessScopeChoice.ParentFolder);
        other.IsCheckedChanged += (_, _) => Choose(other, FileAccessScopeChoice.OtherFolder);
        var browse = new Button { Content = "Browse..." };
        AutomationProperties.SetName(browse, "Choose another folder that contains the requested path");
        browse.Click += OnBrowseClick;
        Content = new StackPanel
        {
            Margin = new(20), Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = card.ScriptText + " requests " + card.AccessText + " access",
                    FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap,
                },
                new SelectableTextBlock { Text = card.TargetText, TextWrapping = TextWrapping.Wrap },
                target,
                parent,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { other, browse } },
                explanation,
                new TextBlock { Text = FileAccessCardViewModel.HandleDisclosure, TextWrapping = TextWrapping.Wrap, Opacity = 0.8 },
                new WrapPanel { Children = { allowOnce, allowSession, allowAlways, neverAllow, deny } },
            },
        };
        card.PropertyChanged += (_, _) => Dispatcher.UIThread.Post(Refresh);
        Opened += (_, _) => Present();
        Activated += (_, _) => Present();
        Closed += (_, _) =>
        {
            arming.Stop();
            card.Cancel();
        };
        arming.Tick += (_, _) => Refresh();
        Refresh();
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD100",
        Justification = "Avalonia Click boundary; expected folder-dialog and check failures are shown on the card.")]
    private async void OnBrowseClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        try { await card.BrowseAsync(CancellationToken.None); }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        { explanation.Text = "The folder dialog or folder check is unavailable. Choose another scope."; }
        Refresh();
    }

    private void Present()
    {
        card.MarkPresented();
        arming.Start();
        Refresh();
    }

    private void Choose(RadioButton source, FileAccessScopeChoice choice)
    {
        if (source.IsChecked == true && card.Choice != choice) { card.Choice = choice; }
    }

    private void Refresh()
    {
        target.IsChecked = card.Choice == FileAccessScopeChoice.Target;
        parent.IsChecked = card.Choice == FileAccessScopeChoice.ParentFolder;
        other.IsChecked = card.Choice == FileAccessScopeChoice.OtherFolder;
        other.Content = card.OtherFolderLabel;
        if (card.Explanation.Length != 0) { explanation.Text = card.Explanation; }
        var armed = card.IsArmed;
        allowOnce.IsEnabled = armed;
        allowSession.IsEnabled = armed && card.OffersAllowSession;
        allowAlways.IsEnabled = armed && card.OffersAllowAlways;
        neverAllow.IsEnabled = armed;
        deny.IsEnabled = armed;
        if (armed) { arming.Stop(); }
    }

    private Button Answer(string label, FileAccessDecision decision, string automation)
    {
        var button = new Button { Content = label, Margin = new(0, 0, 8, 0), IsEnabled = false };
        AutomationProperties.SetName(button, automation);
        button.Click += (_, _) =>
        {
            if (card.Answer(decision, RequestOrigin.LocalUi, () => IsVisible && IsActive)) { Close(); }
            else { Refresh(); }
        };
        return button;
    }

    private static RadioButton Radio(string automation)
    {
        var radio = new RadioButton { GroupName = "FileAccessScope" };
        AutomationProperties.SetName(radio, automation);
        return radio;
    }
}
