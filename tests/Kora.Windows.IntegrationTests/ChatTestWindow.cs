using Avalonia.Controls;

using Kora.Application.ViewModels;

namespace Kora.Windows.IntegrationTests;

/// <summary>Mount the real Chat control without composing an application or an additional session surface.</summary>
internal sealed class ChatTestWindow : Window
{
    private readonly SessionsPresentationOwner presentation;
    internal SessionInteractionView Chat { get; }

    internal ChatTestWindow(SessionsViewModel model, SessionsPresentationOwner? owner = null)
    {
        Width = 1100;
        Height = 820;
        presentation = owner ?? new(model);
        DataContext = model;
        Chat = new SessionInteractionView();
        Content = Chat;
        NameScope.SetNameScope(this, NameScope.GetNameScope(Chat));
        presentation.Attach(this);
    }

    internal void ClosePrivate() => presentation.Revoke();

    internal void ShowActivity(bool requests = true)
    {
        Show();
        Chat.ShowReviewTarget(activity: true);
        if (requests) { Chat.ShowRequests(); }
        UpdateLayout();
    }

    internal void ShowNameSearch()
    {
        Chat.FindControl<CheckBox>("SearchSessionNames")!.IsChecked = true;
        Chat.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ToggleSessionSearch")!.IsChecked = true;
        UpdateLayout();
    }

    internal static void Bind(SessionsWindowController controller, MainViewModel main) =>
        controller.CreateInteraction = (model, owner) =>
        {
            var window = new ResponseWindow(main);
            window.AttachSessions(model, owner, controller.Open);
            return window;
        };
}
