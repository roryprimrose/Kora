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
    Func<SessionKnowledgeSourceWorkflow> createWorkflow, TimeProvider? time = null)
{
    private static string LinkDisclosure => "Link one of your knowledge sources to ask questions about it in this conversation. "
        + $"Nothing is copied into the conversation, and {AssistantNameDisplay.Current.Name} only opens the source when you choose Open linked source. "
        + "If the source is refreshed, turned off or removed, the link stops working; unlink it and link it again. "
        + "Unlinking doesn't change the source or the conversation.";
    private Action? close;
    internal void Close() => close?.Invoke();

    internal async Task OpenAsync(SessionWorkspaceEntry target, Func<bool> admitted, CancellationToken token,
        RequestOrigin origin = RequestOrigin.LocalUi, Action? presented = null, Window? presenter = null)
    {
        Kora.Application.Hosting.SessionConversationService.RequireOriginalSource(origin);
        if (close is not null) { throw new InvalidOperationException("Close the open knowledge source window first."); }
        var parent = presenter ?? owner() ?? throw new InvalidOperationException($"{AssistantNameDisplay.Current.Name} couldn't open the knowledge source window. Try again.");
        // Avalonia refuses to show a window whose owner is hidden, so fail before reading anything.
        if (!parent.IsVisible) { throw new InvalidOperationException(SessionsViewModel.KnowledgeSourceSurfaceHidden); }
        await using var workflow = createWorkflow();
        var clock = time ?? TimeProvider.System;
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var native = host.CaptureKnowledgeSourceAnswerEligibility(origin);
        bool Current() => !lifetime.IsCancellationRequested && admitted() && native();
        var window = new Window { Title = WindowTitle, Width = 820, Height = 760,
            ShowActivated = origin != RequestOrigin.ActivatedVoice };
        var body = new StackPanel { Spacing = 8, Margin = new(16) };
        window.Content = new ScrollViewer { Content = body };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        var detail = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 180, IsVisible = false };
        // The opened source preview survives question edits; anything else replacing or clearing it retires it.
        var presentingPreview = false;
        var previewShown = false;
        detail.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
            {
                detail.IsVisible = !string.IsNullOrEmpty(detail.Text);
                previewShown = presentingPreview && detail.IsVisible;
            }
        };
        IReadOnlyList<KnowledgeSource> registered = [];
        Action refresh = static () => { };
        var choices = new ComboBox
        {
            PlaceholderText = "Choose a knowledge source",
            ItemTemplate = new FuncDataTemplate<KnowledgeSource>((item, _) => new TextBlock { Text = item?.Name }),
        };
        var question = new TextBox { PlaceholderText = "Ask a question about the linked source" };
        AutomationProperties.SetName(choices, "Knowledge source to link to this conversation");
        AutomationProperties.SetName(question, "Question about the linked source");
        AutomationProperties.SetName(status, "Knowledge source status");
        AutomationProperties.SetName(detail, "Source details");
        var citations = new StackPanel { Spacing = 4 };
        SessionKnowledgeSourceBinding? binding = null;
        SessionKnowledgeSourceWorkflow.BindingReview? bindingReview = null;
        SessionKnowledgeSourceBinding? detachReview = null;
        DateTimeOffset detachExpiresAt = default;
        HostRequest? detachOriginal = null;
        Func<bool> reviewAdmission = Current;
        KnowledgeSourceLinkVoiceCommand.Operation? voiceReview = null;
        var voiceRead = false;
        SessionKnowledgeSourceWorkflow.OpenedSource? opened = null;
        KnowledgeSourceAnswerReview? answerReview = null;
        Func<bool> questionAdmission = Current;
        var questionVoiceStatus = "Read the source answer in this window.";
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
            detachOriginal = null;
            voiceReview = null;
            voiceRead = false;
            answerReview?.Revoke();
            answerReview = null;
            citations.Children.Clear();
            if (!previewShown) { detail.Text = null; }
            refresh();
        }
        var stopping = false;
        IKnowledgeSourceLinkVoiceTarget? voiceTarget = null;
        IKnowledgeSourceQuestionVoiceTarget? questionVoiceTarget = null;
        void Stop()
        {
            if (stopping) { return; }
            stopping = true;
            if (voiceTarget is not null) { host.UnbindKnowledgeSourceLinkVoice(voiceTarget); }
            if (questionVoiceTarget is not null) { host.UnbindKnowledgeSourceQuestionVoice(questionVoiceTarget); }
            RetireInput(cancel: false);
            opened = null;
            detail.Text = null;
            stopped.TrySetResult();
            window.Close();
        }
        close = Stop;
        window.Closed += (_, _) => Stop();
        choices.SelectionChanged += (_, _) =>
        {
            RetireInput();
            if (binding is null && executing is null)
            {
                status.Text = choices.SelectedItem is KnowledgeSource selected
                    ? $"Choose Review link to check {selected.Name} before it's linked to this conversation."
                    : DescribeLink(binding, registered);
            }
        };
        void PrivacyChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (!Current()) { Stop(); }
        }
        void PrivacyClosed(object? sender, EventArgs args) => Stop();
        host.PropertyChanged += PrivacyChanged;
        host.PrivacyClosureRequested += PrivacyClosed;
        using var cancellation = token.Register(() => Dispatcher.UIThread.Post(Stop));
        async Task Execute(Func<CancellationToken, Task> action, RequestOrigin origin = RequestOrigin.LocalUi)
        {
            if (executing is not null)
            {
                if (origin == RequestOrigin.ActivatedVoice) { throw new InvalidOperationException("Another source action is still running."); }
                host.ReportHostInteractionFailure("Another source action is still running. Wait for it or cancel it, then try again.");
                return;
            }
            using var execution = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            executing = execution;
            using var activity = HostActivity.BeginRoot(HostRequest.Create(origin),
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
                if (origin == RequestOrigin.ActivatedVoice) { throw; }
            }
            catch (SourceActionRefusedException refused)
            {
                status.Text = refused.Message;
                host.ReportHostInteractionFailure(refused.Message);
                activity.Complete(HostOperationOutcome.Failed);
                if (origin == RequestOrigin.ActivatedVoice) { throw; }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                detail.Text = null;
                citations.Children.Clear();
                status.Text = "That didn't work. Check the conversation to see what was saved before you try again.";
                host.ReportHostInteractionFailure("That source action didn't finish. Check the conversation before trying again.");
                activity.Complete(HostOperationOutcome.Failed);
                if (origin == RequestOrigin.ActivatedVoice) { throw; }
            }
            finally { executing = null; choices.IsEnabled = true; refresh(); }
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
        body.Children.Add(status);
        body.Children.Add(new TextBlock
        {
            Text = "Conversation: " + (target.Metadata?.Name.Value ?? SessionName.Default) + "\n" + LinkDisclosure,
            TextWrapping = TextWrapping.Wrap,
        });
        body.Children.Add(choices);
        async Task ReviewLink(CancellationToken cancellationToken, Func<bool>? voiceAdmission = null)
        {
            if (binding is not null) { throw new InvalidOperationException("Review and confirm detach before selecting another association."); }
            if (choices.SelectedItem is not KnowledgeSource { State: KnowledgeSourceState.Enabled } source)
            { throw new InvalidOperationException("Explicitly select one existing enabled source."); }
            RetireInput(cancel: false);
            bool Admitted() => Current() && (voiceAdmission?.Invoke() ?? true);
            bindingReview = await workflow.ReviewBindingAsync(target, source, Admitted, cancellationToken);
            reviewAdmission = Admitted;
            status.Text = "Check the details below, then choose Link source to link " + source.Name + " to this conversation.";
            detail.Text = $"Source: {source.Name}\nFolder: {source.Folder.CanonicalPath}\n"
                + $"{KnowledgeSourcesView.DescribeScope(source.Folder.Scope)}; {KnowledgeSourcesView.Count(source.Folder.Files.Count, "file")}; "
                + $"{source.StoredBytes} bytes saved.\n"
                + $"Last changed: {LocalTimeDisplay.Format(source.ChangedAt)}\n\n"
                + string.Join("\n", source.Folder.Files.Select(file => file.CanonicalPath))
                + "\n\n" + LinkDisclosure;
        }
        async Task ConfirmLink(CancellationToken cancellationToken)
        {
            var exact = bindingReview ?? throw new InvalidOperationException("Review an exact source association first.");
            if (!reviewAdmission() || voiceReview is not null && !voiceRead)
            { throw new InvalidOperationException("The exact source readback has not completed."); }
            bindingReview = null;
            binding = await workflow.ConfirmBindingAsync(exact, reviewAdmission, cancellationToken);
            status.Text = $"Knowledge source linked: {exact.Source.Name}. Choose Open linked source when you want to use it.";
            detail.Text = null;
            voiceReview = null;
        }
        var reviewLinkButton = Action("Review link", cancellationToken => ReviewLink(cancellationToken));
        var linkButton = Action("Link source", ConfirmLink);
        body.Children.Add(reviewLinkButton);
        body.Children.Add(linkButton);
        async Task OpenLinkedSource(CancellationToken cancellationToken)
        {
            var exact = binding ?? throw new InvalidOperationException("No source association exists.");
            RetireInput(cancel: false);
            opened = null;
            detail.Text = null;
            opened = await workflow.OpenSourceAsync(target, exact, Current, cancellationToken);
            presentingPreview = true;
            try { detail.Text = string.Join("\n\n", opened.Revision.Files.Select(file => file.Text)); }
            finally { presentingPreview = false; }
            status.Text = "Linked source opened. Ask a question below.";
        }
        var openButton = Action("Open linked source", OpenLinkedSource);
        body.Children.Add(openButton);
        body.Children.Add(question);
        question.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
            {
                RetireInput();
                status.Text = $"Question changed. Choose Find excerpts to check it before {AssistantNameDisplay.Current.Name} answers.";
            }
        };
        async Task FindExcerpts(CancellationToken cancellationToken)
        {
            var source = opened ?? throw new InvalidOperationException("Explicitly open the associated source first.");
            var epoch = inputEpoch;
            var admitted = questionAdmission;
            bool QuestionCurrent() => Current() && admitted() && epoch == inputEpoch && ReferenceEquals(opened, source);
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
                + $"Files may contain private information; {AssistantNameDisplay.Current.Name} checks for some, but can't catch everything. "
                + "The question and answer are saved in this conversation like the rest of its history. "
                + "Choose Get answer before " + LocalTimeDisplay.Format(exact.ExpiresAt) + ".";
            status.Text = "Check the question and excerpts below, then choose Get answer.";
        }
        var findButton = Action("Find excerpts", cancellationToken =>
        {
            questionAdmission = Current;
            return FindExcerpts(cancellationToken);
        });
        body.Children.Add(findButton);
        async Task GetAnswer(CancellationToken cancellationToken)
        {
            var exact = answerReview ?? throw new InvalidOperationException("Review the current question and excerpts first.");
            var source = opened;
            var epoch = inputEpoch;
            var admitted = questionAdmission;
            bool QuestionCurrent() => Current() && admitted() && epoch == inputEpoch && ReferenceEquals(opened, source);
            var result = await workflow.AnswerAsync(exact, QuestionCurrent, cancellationToken);
            if (!QuestionCurrent()) { throw new OperationCanceledException("Question or target changed."); }
            status.Text = KnowledgeSourcesView.DescribeOutcome(result.Outcome) + " "
                + (result.Outcome is LocalFileAnswerOutcome.Succeeded or LocalFileAnswerOutcome.Unsupported
                    ? "The question and answer are saved in this conversation."
                    : "No answer was saved. Check the conversation before you try again.");
            detail.Text = string.Join("\n\n", result.Claims.Select(claim => claim.Text));
            questionVoiceStatus = KnowledgeSourcesView.DescribeOutcome(result.Outcome) + " Read the result in the source window.";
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
        }
        var answerButton = Action("Get answer", GetAnswer);
        body.Children.Add(answerButton);
        body.Children.Add(detail);
        body.Children.Add(citations);
        async Task ReviewUnlink(CancellationToken cancellationToken)
        {
            RetireInput(cancel: false);
            await workflow.RevokeAsync();
            opened = null;
            detail.Text = null;
            detachReview = binding ?? throw new InvalidOperationException("No association exists.");
            detachOriginal = HostActivity.RequireCurrent().Request;
            detachExpiresAt = clock.GetUtcNow().AddMinutes(2);
            reviewAdmission = Current;
            cancellationToken.ThrowIfCancellationRequested();
            status.Text = "Unlink this source from the conversation? The source and the conversation aren't changed. "
                + "Choose Unlink source within two minutes to confirm, or Cancel unlink to keep it linked.";
        }
        async Task ConfirmUnlink(CancellationToken cancellationToken)
        {
            var exact = detachReview ?? throw new InvalidOperationException("Review the exact detach operation first.");
            var now = clock.GetUtcNow();
            if (now >= detachExpiresAt)
            {
                RetireInput(cancel: false);
                throw new SourceActionRefusedException("The unlink check expired, so the source is still linked. "
                    + "Choose Review unlink to check it again.");
            }
            if (!reviewAdmission() || now < detachExpiresAt.AddMinutes(-2))
            {
                RetireInput(cancel: false);
                throw new SourceActionRefusedException("The unlink check is no longer current, so the source is still linked. "
                    + "Choose Review unlink to check it again.");
            }
            if (voiceReview is not null && !voiceRead)
            {
                throw new SourceActionRefusedException("The unlink details haven't been read aloud yet, so the source is still linked. "
                    + "Wait for them to finish, or choose Cancel unlink.");
            }
            if (HostActivity.RequireCurrent().Request.RequestId == detachOriginal?.RequestId)
            {
                throw new SourceActionRefusedException("Unlinking needs a separate confirmation, so the source is still linked. "
                    + "Choose Unlink source to confirm, or Cancel unlink.");
            }
            detachReview = null;
            await workflow.DetachAsync(target, exact, reviewAdmission, cancellationToken);
            binding = null;
            status.Text = "Knowledge source unlinked. The source and the conversation weren't changed."
                + (registered.Any(item => item.State == KnowledgeSourceState.Enabled)
                    ? " To link one, choose it below, then choose Review link." : string.Empty);
            voiceReview = null;
        }
        var reviewUnlinkButton = Action("Review unlink", ReviewUnlink);
        var unlinkButton = Action("Unlink source", ConfirmUnlink);
        var cancelUnlinkButton = Action("Cancel unlink", _ =>
        {
            if (detachReview is null) { throw new InvalidOperationException("No unlink is waiting for confirmation."); }
            RetireInput(cancel: false);
            status.Text = "Unlink cancelled. The source is still linked to this conversation.";
            return Task.CompletedTask;
        });
        body.Children.Add(reviewUnlinkButton);
        body.Children.Add(unlinkButton);
        body.Children.Add(cancelUnlinkButton);
        body.Children.Add(Action("Close", _ => { Stop(); return Task.CompletedTask; }));
        void UpdateView()
        {
            var linked = binding is not null;
            var unlinking = detachReview is not null;
            choices.IsVisible = !linked && choices.ItemCount > 0;
            reviewLinkButton.IsVisible = choices.IsVisible && bindingReview is null && choices.SelectedItem is not null;
            linkButton.IsVisible = !linked && bindingReview is not null;
            openButton.IsVisible = linked && !unlinking && (opened is null || !previewShown) && IsUsable(binding!, registered);
            question.IsVisible = linked && !unlinking && opened is not null;
            findButton.IsVisible = question.IsVisible;
            answerButton.IsVisible = question.IsVisible && answerReview is not null;
            reviewUnlinkButton.IsVisible = linked && !unlinking;
            unlinkButton.IsVisible = linked && unlinking;
            cancelUnlinkButton.IsVisible = linked && unlinking;
        }
        refresh = UpdateView;
        voiceTarget = new VoiceTarget(() => !stopping && Current(), () => status.Text ?? string.Empty,
            async (command, admitted, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Current() || !admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
                if (executing is not null) { throw new InvalidOperationException("Another source action is still running."); }
                if (command.Action == KnowledgeSourceLinkVoiceCommand.Operation.ReviewLink)
                {
                    var sources = (choices.ItemsSource as IEnumerable<KnowledgeSource> ?? [])
                        .Where(source => source.State == KnowledgeSourceState.Enabled
                            && string.Equals(source.Name, command.SourceName, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (sources.Length != 1) { throw new InvalidOperationException("Name exactly one enabled source."); }
                    choices.SelectedItem = sources[0];
                }
                string? readback = null;
                operation = Execute(async actionToken =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
                    if (command.Action == KnowledgeSourceLinkVoiceCommand.Operation.ReviewLink)
                    {
                        await ReviewLink(actionToken, admitted);
                        var exact = bindingReview!;
                        readback = $"Link {exact.Source.Name} to conversation {target.Metadata?.Name.Value ?? SessionName.Default}. "
                            + $"Folder {exact.Source.Folder.CanonicalPath}, {exact.Source.Folder.Files.Count} files. "
                            + $"Registered version {exact.Source.Version}, revision {exact.Revision.RevisionId}. "
                            + "Nothing is copied into the conversation. If the source changes, the link stops working. "
                            + "Say confirm source link within two minutes, or choose Link source. Say cancel source link to cancel.";
                    }
                    else if (command.Action == KnowledgeSourceLinkVoiceCommand.Operation.ReviewUnlink)
                    {
                        await ReviewUnlink(actionToken);
                        readback = $"Unlink the knowledge source from conversation {target.Metadata?.Name.Value ?? SessionName.Default}. "
                            + "Only the link is removed. The source and the conversation are kept unchanged. "
                            + "Say confirm source unlink within two minutes, or choose Unlink source. Say cancel source link to cancel.";
                    }
                    else { throw new InvalidOperationException("Review a source link or unlink first."); }
                    reviewAdmission = () => Current() && admitted();
                    voiceReview = command.Action;
                    detail.Text = readback;
                    status.Text = $"Check the details below. {AssistantNameDisplay.Current.Name} will speak them before voice confirmation is available.";
                }, RequestOrigin.ActivatedVoice);
                await operation;
                return readback ?? throw new InvalidOperationException("Source review did not complete.");
            },
            () =>
            {
                if (!reviewAdmission() || voiceReview is null)
                { throw new InvalidOperationException("Source review changed before readback completed."); }
                voiceRead = true;
            },
            (confirmation, cancellationToken) =>
            {
                if (!voiceRead || !reviewAdmission()
                    || !(confirmation == KnowledgeSourceLinkVoiceCommand.Operation.ConfirmLink
                        && voiceReview == KnowledgeSourceLinkVoiceCommand.Operation.ReviewLink
                        || confirmation == KnowledgeSourceLinkVoiceCommand.Operation.ConfirmUnlink
                        && voiceReview == KnowledgeSourceLinkVoiceCommand.Operation.ReviewUnlink))
                { throw new InvalidOperationException("Confirm the exact spoken source operation."); }
                cancellationToken.ThrowIfCancellationRequested();
                return operation = Execute(confirmation == KnowledgeSourceLinkVoiceCommand.Operation.ConfirmLink
                    ? ConfirmLink : ConfirmUnlink, RequestOrigin.ActivatedVoice);
            },
            () => RetireInput());
        questionVoiceTarget = new QuestionVoiceTarget(() => !stopping && Current(), () => questionVoiceStatus,
            async (command, admitted, cancellationToken) =>
            {
                if (!admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
                if (executing is not null) { throw new InvalidOperationException("Another source action is still running."); }
                if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Find)
                {
                    RetireInput(cancel: false);
                    question.Text = command.Question;
                    questionAdmission = admitted;
                }
                operation = Execute(async actionToken =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
                    if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Open)
                    {
                        await OpenLinkedSource(actionToken);
                        questionVoiceStatus = "Linked source opened. Its contents are shown in the source window.";
                    }
                    else if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Find)
                    {
                        await FindExcerpts(actionToken);
                        questionVoiceStatus = answerReview is { } exact
                            ? $"{KnowledgeSourcesView.Count(exact.Search.Citations.Count, "excerpt")} found. Check them in the source window."
                            : status.Text ?? throw new InvalidOperationException("Source search did not complete.");
                    }
                    else { throw new InvalidOperationException("Open the source or find excerpts first."); }
                }, RequestOrigin.ActivatedVoice);
                await operation;
                return questionVoiceStatus;
            },
            (admitted, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (executing is not null || !Current() || !questionAdmission())
                { throw new InvalidOperationException("Wait for source work to finish and find excerpts again."); }
                var exact = answerReview ?? throw new InvalidOperationException("Find excerpts before asking for an answer.");
                var epoch = inputEpoch;
                var original = questionAdmission;
                bool Admitted() => Current() && admitted() && original() && epoch == inputEpoch
                    && ReferenceEquals(answerReview, exact);
                questionAdmission = Admitted;
                return Task.FromResult(workflow.PrepareVoiceAnswerReadback(exact, Admitted));
            },
            () => workflow.CompleteVoiceAnswerReadback(answerReview
                ?? throw new InvalidOperationException("The question review was retired.")),
            cancellationToken =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return operation = Execute(GetAnswer, RequestOrigin.ActivatedVoice);
            },
            () => { RetireInput(); questionAdmission = Current; });
        try
        {
            binding = await workflow.ReadBindingAsync(target, token);
            registered = await workflow.ListSourcesAsync(token);
            choices.ItemsSource = registered.Where(item => item.State == KnowledgeSourceState.Enabled).ToArray();
            choices.SelectedIndex = -1;
            if (!Current()) { throw new InvalidOperationException("The knowledge source window was closed before it opened. Try again."); }
            status.Text = DescribeLink(binding, registered);
            UpdateView();
            window.Show(parent);
            if (origin != RequestOrigin.ActivatedVoice) { window.Activate(); }
            if (!Current()) { throw new OperationCanceledException("Conversation source presentation changed."); }
            host.BindKnowledgeSourceLinkVoice(voiceTarget);
            host.BindKnowledgeSourceQuestionVoice(questionVoiceTarget);
            presented?.Invoke();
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
            host.UnbindKnowledgeSourceLinkVoice(voiceTarget);
            host.UnbindKnowledgeSourceQuestionVoice(questionVoiceTarget);
            host.PropertyChanged -= PrivacyChanged;
            host.PrivacyClosureRequested -= PrivacyClosed;
            close = null;
            await lifetime.CancelAsync();
            window.Close();
            window.Content = null;
        }
    }

    internal const string WindowTitle = "Knowledge source for this conversation";

    // Uses only the list read when the window opened; it never opens the source to decide.
    private static bool IsUsable(SessionKnowledgeSourceBinding binding, IReadOnlyList<KnowledgeSource> registered) =>
        registered.Any(item => item.Id == binding.Source.SourceId && item.Version == binding.SourceVersion
            && item.State == KnowledgeSourceState.Enabled);

    internal static string DescribeLink(SessionKnowledgeSourceBinding? binding, IReadOnlyList<KnowledgeSource> registered)
    {
        if (binding is null)
        {
            const string unlinked = "No knowledge source is linked to this conversation.";
            if (registered.Count == 0)
            {
                return unlinked + " You don't have any knowledge sources yet. To add one, open Customizations and choose "
                    + "Knowledge sources, then open this window again.";
            }
            return registered.Any(item => item.State == KnowledgeSourceState.Enabled)
                ? unlinked + " Choose one below, then choose Review link."
                : unlinked + " None of your knowledge sources is ready to link. Refresh one in Customizations > Knowledge sources, "
                    + "then open this window again.";
        }
        var source = registered.FirstOrDefault(item => item.Id == binding.Source.SourceId);
        if (IsUsable(binding, registered))
        {
            return $"Linked knowledge source: {source!.Name}. It hasn't been opened yet; "
                + "choose Open linked source when you want to ask about it.";
        }
        var reason = source switch
        {
            null => "was removed",
            { State: KnowledgeSourceState.Disabled } => "was turned off",
            { State: KnowledgeSourceState.Enabled } => "was refreshed after it was linked",
            _ => "can't be used until it's refreshed",
        };
        return (source is null ? "The linked knowledge source " : $"The linked knowledge source, {source.Name}, ") + reason
            + ", so this link no longer works. To use the source here, choose Review unlink and then Unlink source, then link it again.";
    }

    // Refusals that leave nothing changed and carry their own plain-English recovery status.
    private sealed class SourceActionRefusedException(string message) : InvalidOperationException(message);

    private sealed class VoiceTarget(Func<bool> current, Func<string> status,
        Func<KnowledgeSourceLinkVoiceCommand, Func<bool>, CancellationToken, Task<string>> prepare,
        Action complete, Func<KnowledgeSourceLinkVoiceCommand.Operation, CancellationToken, Task> confirm,
        Action cancel) : IKnowledgeSourceLinkVoiceTarget
    {
        public bool IsCurrent => current();
        public string Status => status();
        public Task<string> PrepareVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand command, Func<bool> admitted, CancellationToken token) =>
            prepare(command, admitted, token);
        public void CompleteVoiceReadback() => complete();
        public Task ConfirmVoiceReviewAsync(KnowledgeSourceLinkVoiceCommand.Operation operation, CancellationToken token) => confirm(operation, token);
        public void CancelVoiceReview() => cancel();
    }

    private sealed class QuestionVoiceTarget(Func<bool> current, Func<string> status,
        Func<KnowledgeSourceQuestionVoiceCommand, Func<bool>, CancellationToken, Task<string>> execute,
        Func<Func<bool>, CancellationToken, Task<string>> prepare, Action complete,
        Func<CancellationToken, Task> confirm, Action cancel) : IKnowledgeSourceQuestionVoiceTarget
    {
        public bool IsCurrent => current();
        public string Status => status();
        public Task<string> ExecuteVoiceAsync(KnowledgeSourceQuestionVoiceCommand command, Func<bool> admitted, CancellationToken token) =>
            execute(command, admitted, token);
        public Task<string> PrepareVoiceAnswerAsync(Func<bool> admitted, CancellationToken token) => prepare(admitted, token);
        public void CompleteVoiceReadback() => complete();
        public Task ConfirmVoiceAnswerAsync(CancellationToken token) => confirm(token);
        public void CancelVoiceQuestion() => cancel();
    }
}
