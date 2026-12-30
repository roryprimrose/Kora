using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Kora;

internal sealed partial class SessionInteractionView
{
    private TextBox? newChatInput;
    private long newChatControl;

    private TextBox BeginNewChatInput(SessionsViewModel model)
    {
        if (IsNarrow && narrowSidebarRequested) { OnToggleSessionSidebar(this, new RoutedEventArgs()); }
        ConversationTabs.SelectedItem = ConversationTab;

        // A distinct, unbound editor keeps text and late input callbacks out of all existing sessions.
        var input = new TextBox
        {
            AcceptsReturn = true,
            IsUndoEnabled = false,
            Classes = { "session-composer" },
            MaxHeight = 160,
            TextWrapping = TextWrapping.Wrap,
            PlaceholderText = "Message the new session",
        };
        AutomationProperties.SetName(input, "Message for the new session");
        // Consume the usual send shortcuts without sending: the real Send button stays hidden for this editor's lifetime.
        NativeComposerSubmitBinding.Bind(input, SubmitMessage, () => model.EnterSubmitsPrompt);
        newChatControl = model.ConversationReaderControl;
        newChatInput = input;
        NewChatTextHost.Children.Add(input);
        NewChatInputStatus.Text = "Starting a new session. You can type now and send when it opens.";
        SessionComposerBorder.IsVisible = false;
        NewChatInputPanel.IsVisible = true;
        input.Focus();
        return input;
    }

    private bool CompleteNewChatInput(SessionsViewModel model, TextBox input)
    {
        if (model.ComposerDirty)
        {
            RecoverNewChatInput(input);
            return false;
        }
        var focused = input.IsKeyboardFocusWithin;
        var start = input.SelectionStart;
        var end = input.SelectionEnd;
        var caret = input.CaretIndex;
        if (input.Text is { Length: > 0 } text)
        {
            model.ComposerBody = text;
            if (!ReferenceEquals(input, newChatInput)) { return false; }
            if (!string.Equals(model.ComposerBody, text, StringComparison.Ordinal))
            {
                RecoverNewChatInput(input);
                return false;
            }
        }
        ClearNewChatInput();
        if (focused)
        {
            SessionComposer.Focus();
            SessionComposer.CaretIndex = caret;
            SessionComposer.SelectionStart = start;
            SessionComposer.SelectionEnd = end;
        }
        return true;
    }

    private void RecoverNewChatInput(TextBox input)
    {
        if (string.IsNullOrEmpty(input.Text)) { ClearNewChatInput(); return; }
        input.IsReadOnly = true;
        NewChatInputStatus.Text = "This text wasn't added to a session. Copy it before you discard it or close this view.";
        DiscardNewChatInput.IsVisible = true;
    }

    private void ClearNewChatInput()
    {
        if (newChatInput is not { } input) { return; }
        newChatInput = null;
        input.IsReadOnly = true;
        input.Text = null;
        NewChatTextHost.Children.Clear();
        DiscardNewChatInput.IsVisible = false;
        NewChatInputPanel.IsVisible = false;
        SessionComposerBorder.IsVisible = true;
    }
}
