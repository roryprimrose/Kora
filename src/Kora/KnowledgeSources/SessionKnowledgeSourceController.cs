using System.ComponentModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Threading;
using Kora.Application.KnowledgeSources;
using Kora.Application.Presentation;
using Kora.Application.ViewModels;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;
using Kora.Core.Storage;

namespace Kora.KnowledgeSources;

internal sealed class SessionKnowledgeSourceController(MainViewModel host, Func<Window?> owner,
    Func<SessionKnowledgeSourceWorkflow> createWorkflow)
{
    private const string LinkDisclosure = "Link one of your knowledge sources to ask questions about it in this conversation. "
        + "Nothing is copied into the conversation, and Kora only opens the source when you choose Open linked source. "
        + "If the source is refreshed, turned off or removed, the link stops working; unlink it and link it again. "
        + "Unlinking doesn't change the source or the conversation.";
    private Action? close;
    internal void Close() => close?.Invoke();

    internal async Task OpenAsync(SessionWorkspaceEntry target, Func<bool> admitted, CancellationToken token)
    {
        if (close is not null) { throw new InvalidOperationException("Close the open documentation source window first."); }
        var parent = owner() ?? throw new InvalidOperationException("Kora couldn't open the documentation source window. Try again.");
        await using var workflow = createWorkflow();
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var native = host.CaptureKnowledgeSourceAnswerEligibility(RequestOrigin.LocalUi);
        bool Current() => !lifetime.IsCancellationRequested && admitted() && native();
        var window = new Window { Title = "Documentation source for this conversation", Width = 820, Height = 760 };
        var body = new StackPanel { Spacing = 8, Margin = new(16) };
        window.Content = new ScrollViewer { Content = body };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var detail = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 180 };
        var choices = new ComboBox
        {
            PlaceholderText = "Choose a knowledge source",
            ItemTemplate = new FuncDataTemplate<KnowledgeSource>((item, _) => new TextBlock { Text = item?.Name }),
        };
        var question = new TextBox { PlaceholderText = "Ask a question about the linked source" };
        AutomationProperties.SetName(choices, "Knowledge source to link to this conversation");
        AutomationProperties.SetName(question, "Question about the linked source");
        AutomationProperties.SetName(status, "Documentation source status");
        AutomationProperties.SetName(detail, "Source details");
        var citations = new StackPanel { Spacing = 4 };
        SessionKnowledgeSourceBinding? binding = null;
        SessionKnowledgeSourceWorkflow.BindingReview? bindingReview = null;
        SessionKnowledgeSourceBinding? detachReview = null;
        SessionKnowledgeSourceWorkflow.OpenedSource? opened = null;
        KnowledgeSourceAnswerReview? answerReview = null;
        CancellationTokenSource? executing = null;
        Task operation = Task.CompletedTask;
        Task inputRetirement = Task.CompletedTask;
        long inputEpoch = 0;
        void RetireInput(bool cancel = true)
        {
            inputEpoch++;
            if (cancel && executing is { } active)
            { inputRetirement = Task.WhenAll(inputRetirement, active.CancelAsync()); }
            bindingReview = null;
            detachReview = null;
            answerReview?.Revoke();
            answerReview = null;
            citations.Children.Clear();
            detail.Text = null;
        }
        var stopping = false;
        void Stop()
        {
            if (stopping) { return; }
            stopping = true;
            RetireInput(cancel: false);
            opened = null;
            stopped.TrySetResult();
            window.Close();
        }
        close = Stop;
        window.Closed += (_, _) => Stop();
        choices.SelectionChanged += (_, _) => RetireInput();
        void PrivacyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (!Current()) { Stop(); }
        }
        void PrivacyClosed(object? sender, EventArgs args) => Stop();
        host.PropertyChanged += PrivacyChanged;
        host.PrivacyClosureRequested += PrivacyClosed;
        using var cancellation = token.Register(() => Dispatcher.UIThread.Post(Stop));
        async Task Execute(Func<CancellationToken, Task> action)
        {
            if (executing is not null)
            { host.ReportHostInteractionFailure("Another source action is still running. Wait for it or cancel it, then try again."); return; }
            using var execution = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            executing = execution;
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Desktop, HostOperation.Request);
            try
            {
                if (!Current()) { throw new InvalidOperationException("Original private conversation admission changed."); }
                choices.IsEnabled = false;
                await action(execution.Token);
                if (!Current()) { throw new OperationCanceledException("Source presentation retired."); }
                activity.Complete(HostOperationOutcome.Completed);
            }
            catch (OperationCanceledException)
            {
                detail.Text = null;
                citations.Children.Clear();
                status.Text = "Stopped. Check the conversation to see what was saved before you try again.";
                activity.Complete(HostOperationOutcome.Cancelled);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                detail.Text = null;
                citations.Children.Clear();
                status.Text = "That didn't work. Check the conversation to see what was saved before you try again.";
                host.ReportHostInteractionFailure("That source action didn't finish. Check the conversation before trying again.");
                activity.Complete(HostOperationOutcome.Failed);
            }
            finally { executing = null; choices.IsEnabled = true; }
        }
        Button Action(string label, Func<CancellationToken, Task> action)
        {
            var button = new Button { Content = label };
            AutomationProperties.SetName(button, label);
            button.Command = new Kora.Application.Infrastructure.AsyncCommand(
                () => operation = Execute(action),
                _ => host.ReportHostInteractionFailure("That source action didn't work. Try again."));
            return button;
        }
        body.Children.Add(new TextBlock
        {
            Text = "Conversation: " + (target.Metadata?.Name.Value ?? SessionName.Default) + "\n" + LinkDisclosure,
            TextWrapping = TextWrapping.Wrap,
        });
        body.Children.Add(choices);
        body.Children.Add(Action("Review link", async cancellationToken =>
        {
            if (binding is not null) { throw new InvalidOperationException("Review and confirm detach before selecting another association."); }
            if (choices.SelectedItem is not KnowledgeSource { State: KnowledgeSourceState.Enabled } source)
            { throw new InvalidOperationException("Explicitly select one existing enabled source."); }
            RetireInput(cancel: false);
            bindingReview = await workflow.ReviewBindingAsync(target, source, Current, cancellationToken);
            status.Text = "Check the details below, then choose Link source to link " + source.Name + " to this conversation.";
            detail.Text = $"Source: {source.Name}\nFolder: {source.Folder.CanonicalPath}\n"
                + $"{KnowledgeSourcesView.DescribeScope(source.Folder.Scope)}; {KnowledgeSourcesView.Count(source.Folder.Files.Count, "file")}; "
                + $"{source.StoredBytes} bytes saved.\n"
                + $"Last changed: {LocalTimeDisplay.Format(source.ChangedAt)}\n\n"
                + string.Join("\n", source.Folder.Files.Select(file => file.CanonicalPath))
                + "\n\n" + LinkDisclosure;
        }));
        body.Children.Add(Action("Link source", async cancellationToken =>
        {
            var exact = bindingReview ?? throw new InvalidOperationException("Review an exact source association first.");
            bindingReview = null;
            binding = await workflow.ConfirmBindingAsync(exact, Current, cancellationToken);
            status.Text = "Source linked. Choose Open linked source when you want to use it.";
            detail.Text = null;
        }));
        body.Children.Add(Action("Open linked source", async cancellationToken =>
        {
            var exact = binding ?? throw new InvalidOperationException("No source association exists.");
            RetireInput(cancel: false);
            opened = await workflow.OpenSourceAsync(target, exact, Current, cancellationToken);
            detail.Text = string.Join("\n\n", opened.Revision.Files.Select(file => file.Text));
            status.Text = "Linked source opened. Ask a question below.";
        }));
        body.Children.Add(question);
        question.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
            {
                RetireInput();
                status.Text = "Question changed. Choose Find excerpts to check it before Kora answers.";
            }
        };
        body.Children.Add(Action("Find excerpts", async cancellationToken =>
        {
            var source = opened ?? throw new InvalidOperationException("Explicitly open the associated source first.");
            var epoch = inputEpoch;
            bool QuestionCurrent() => Current() && epoch == inputEpoch && ReferenceEquals(opened, source);
            var prepared = await workflow.PrepareQuestionAsync(source, question.Text ?? string.Empty, QuestionCurrent, cancellationToken);
            answerReview = prepared.Review;
            if (prepared.Review is not { } exact)
            { status.Text = KnowledgeSourcesView.DescribeOutcome(prepared.Outcome) + " No answer was given."; return; }
            var omitted = exact.Search.MatchingChunks - exact.Search.Citations.Count;
            detail.Text = $"Question:\n{exact.Question}\n\nThe answer will be added to this conversation.\n"
                + $"Using {KnowledgeSourcesView.Count(exact.Search.Citations.Count, "excerpt")} ({exact.ExcerptUtf8Bytes} bytes)."
                + (omitted > 0 ? $" Other matches not included: {omitted}." : string.Empty) + "\n\n"
                + string.Join("\n\n", exact.Search.Citations.Select(citation => exact.DescribeCitation(citation) + "\n" + citation.Excerpt))
                + "\n\nThe answer comes from the AI model on this PC and uses only these excerpts. No tools or online services are used. "
                + "Files may contain private information; Kora checks for some, but can't catch everything. "
                + "The question and answer are saved in this conversation like the rest of its history. "
                + "Choose Get answer before " + LocalTimeDisplay.Format(exact.ExpiresAt) + ".";
            status.Text = "Check the question and excerpts below, then choose Get answer.";
        }));
        body.Children.Add(Action("Get answer", async cancellationToken =>
        {
            var exact = answerReview ?? throw new InvalidOperationException("Review the current question and excerpts first.");
            var source = opened;
            var epoch = inputEpoch;
            bool QuestionCurrent() => Current() && epoch == inputEpoch && ReferenceEquals(opened, source);
            var result = await workflow.AnswerAsync(exact, QuestionCurrent, cancellationToken);
            if (!QuestionCurrent()) { throw new OperationCanceledException("Question or target changed."); }
            status.Text = KnowledgeSourcesView.DescribeOutcome(result.Outcome) + " "
                + (result.Outcome is LocalFileAnswerOutcome.Succeeded or LocalFileAnswerOutcome.Unsupported
                    ? "The question and answer are saved in this conversation."
                    : "No answer was saved. Check the conversation before you try again.");
            detail.Text = string.Join("\n\n", result.Claims.Select(claim => claim.Text));
            citations.Children.Clear();
            foreach (var citation in result.Claims.SelectMany(claim => claim.Citations).Distinct())
            {
                citations.Children.Add(Action("Show source: " + exact.DescribeCitation(citation), cancellationToken =>
                {
                    if (!QuestionCurrent() || exact.IsRevoked || !ReferenceEquals(answerReview, exact))
                    { throw new InvalidOperationException("The exact source citation was retired."); }
                    cancellationToken.ThrowIfCancellationRequested();
                    var span = exact.ResolveCitation(citation);
                    detail.Text = span.File.Text;
                    detail.SelectionStart = citation.Start;
                    detail.SelectionEnd = citation.Start + citation.Length;
                    detail.CaretIndex = citation.Start;
                    detail.Focus();
                    return Task.CompletedTask;
                }));
            }
        }));
        body.Children.Add(Action("Review unlink", async cancellationToken =>
        {
            RetireInput(cancel: false);
            await workflow.RevokeAsync();
            opened = null;
            detachReview = binding ?? throw new InvalidOperationException("No association exists.");
            cancellationToken.ThrowIfCancellationRequested();
            status.Text = "Unlink this source from the conversation? The source and the conversation aren't changed. Choose Unlink source to confirm.";
        }));
        body.Children.Add(Action("Unlink source", async cancellationToken =>
        {
            var exact = detachReview ?? throw new InvalidOperationException("Review the exact detach operation first.");
            detachReview = null;
            await workflow.DetachAsync(target, exact, Current, cancellationToken);
            binding = null;
            status.Text = "Source unlinked. The source and the conversation weren't changed.";
        }));
        body.Children.Add(status);
        body.Children.Add(detail);
        body.Children.Add(citations);
        body.Children.Add(Action("Close", _ => { Stop(); return Task.CompletedTask; }));
        try
        {
            binding = await workflow.ReadBindingAsync(target, token);
            choices.ItemsSource = await workflow.ListSourcesAsync(token);
            choices.SelectedIndex = -1;
            if (!Current()) { throw new InvalidOperationException("The documentation source window was closed before it opened. Try again."); }
            status.Text = binding is null ? "No source is linked. Choose a knowledge source above, then choose Review link."
                : "A source is linked. It hasn't been opened yet; choose Open linked source to use it.";
            window.Show(parent);
            window.Activate();
#pragma warning disable VSTHRD003 // Joins only this window's lifetime and exact owned native operation.
            await stopped.Task;
            await lifetime.CancelAsync();
            await inputRetirement;
            await workflow.RevokeAsync();
            await operation;
#pragma warning restore VSTHRD003
        }
        finally
        {
            host.PropertyChanged -= PrivacyChanged;
            host.PrivacyClosureRequested -= PrivacyClosed;
            close = null;
            await lifetime.CancelAsync();
            window.Close();
            window.Content = null;
        }
    }
}
