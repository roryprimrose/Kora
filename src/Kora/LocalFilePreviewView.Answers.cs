using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Controls;
using Kora.Core.Context;
using Kora.Application.ViewModels;

namespace Kora;

internal sealed partial class LocalFilePreviewView
{
    private TextBox? answerQuestion;
    private LocalFileAnswerSelection? answerSelection;
    private NamedTextBlock? answerText;
    private ListBox? answerCitations;
    private Func<MainViewModel.LocalFileAnswerVoiceEventArgs, bool>? prepareVoiceAnswer;

    private void ShowAnswer(DockPanel body, LocalFileRevision source,
        Func<string, LocalContextSessionTarget, Func<bool>, CancellationToken, Task<LocalFileAnswerResult>> answer, Func<bool> isCurrent)
    {
        var sourceInput = new HostRequest(new(Guid.NewGuid()), source.Review.Request.SessionId,
            source.Review.Request.TaskId, RequestOrigin.LocalUi);
        var reviewedTarget = LocalContextSessionTarget.ReviewedFresh(sourceInput, HostRequest.Create(RequestOrigin.LocalUi));
        var selection = new LocalFileAnswerSelection();
        answerSelection = selection;
        var question = new TextBox
        {
            PlaceholderText = $"Question: {LocalFileRetrievalPolicy.MaximumQueryCharacters} characters / "
                + $"{LocalFileRetrievalPolicy.MaximumQueryUtf8Bytes} UTF-8 bytes; bounded lexical terms only",
        };
        answerQuestion = question;
        AutomationProperties.SetName(question, "Question using only this exact immutable file snapshot");
        var text = new NamedTextBlock { TextWrapping = TextWrapping.Wrap };
        answerText = text;
        AutomationProperties.SetName(text, "Local file answer outcome and cited model claims");
        var rows = new ListBox
        {
            Height = 100,
            ItemTemplate = new FuncDataTemplate<LocalFileCitation>((citation, _) => new NamedTextBlock
            {
                Text = citation is null ? string.Empty : DescribeCitation(citation),
                TextWrapping = TextWrapping.Wrap,
            }),
        };
        answerCitations = rows;
        AutomationProperties.SetName(rows, "Exact source citations from this successful local file answer");
        bool Current() => isCurrent() && ReferenceEquals(answerSelection, selection);
        var disclosure = new NamedTextBlock { TextWrapping = TextWrapping.Wrap };
        var busy = false;
        var consumed = false;
        var interrupted = false;
        var questionRevision = 0L;
        var review = new Button { Content = "Review another question on this exact snapshot", IsEnabled = false };
        var navigate = new Button { Content = "Show exact answer citation", IsEnabled = false };
        navigate.Command = new AsyncCommand(() => NavigateCitation(selection.Resolve, rows, Current,
            _ => Task.FromResult<IReadOnlyList<LocalFileRevision>>([source]), _ => { }),
            exception => reportFailure("Answer citation unavailable; no source navigation claimed. Failure type: " + exception.GetType().Name));
        rows.SelectionChanged += (_, _) =>
        {
            ClearNavigation();
            navigate.IsEnabled = Current() && rows.SelectedItem is LocalFileCitation;
        };
        void Invalidate()
        {
            selection.Invalidate();
            text.Text = null;
            rows.ItemsSource = null;
            navigate.IsEnabled = false;
            ClearNavigation();
        }
        question.PropertyChanged += (_, args) =>
        {
            if (args.Property != TextBox.TextProperty) { return; }
            Interlocked.Increment(ref questionRevision);
            Invalidate();
            if (busy && Current())
            {
                interrupted = true;
                text.Text = "Question changed. No answer claimed. Waiting for current work to finish before a fresh review.";
            }
        };
        var submit = new Button { Content = "Use this exact snapshot once to answer locally" };
        AutomationProperties.SetName(submit, "Explicit one-question local model source-use request, separate from preview consent");
        async Task<LocalFileAnswerResult?> Submit(LocalContextSessionTarget target, Func<bool> requestCurrent)
        {
            if (busy || consumed || !Current() || !requestCurrent()) { return null; }
            consumed = true;
            busy = true;
            interrupted = false;
            submit.IsEnabled = false;
            review.IsEnabled = false;
            Invalidate();
            try
            {
                var result = await selection.Run(question.Text ?? string.Empty,
                    (text, current, token) => answer(text, target, current, token), () => Current() && requestCurrent());
                if (result is null || !Current() || !requestCurrent()) { return null; }
                text.Text = $"Outcome: {result.Outcome}; model reason: {result.ModelReason?.ToString() ?? "(none)"}.\n"
                + $"Source-use decision: {result.SourceUseDecision?.ToString() ?? "(no refusal decision)"}.\n"
                + $"Execution: {result.ExecutionReason?.ToString() ?? "(not started)"}; durable task: {result.ExecutionState?.ToString() ?? "(none)"}.\n"
                + $"Matching chunks: {result.MatchingChunks}; lexical selection truncated: {result.RetrievalTruncated}.\n"
                + (result.Outcome switch
                {
                    LocalFileAnswerOutcome.SourceUseUnavailable =>
                        "Unavailable: source-use risk screening is incomplete, unknown or not composed. No context or model request is admitted.",
                    LocalFileAnswerOutcome.Denied when result.SourceUseDecision == LocalFileModelUseDecision.Denied =>
                        "Denied: credential-like risk or invalid exact source evidence. No override or model request is admitted.",
                    LocalFileAnswerOutcome.NoEvidence => "No admitted lexical excerpt supports this question. No model was invoked.",
                    LocalFileAnswerOutcome.Unsupported => "The admitted model response reports no supported answer in the selected evidence.",
                    LocalFileAnswerOutcome.ContextLimit => "Complete serialized context exceeds the host budget. Nothing was silently dropped.",
                    LocalFileAnswerOutcome.Succeeded => "Model-generated claims; exact citation identity is verified, not semantic truth. Verify each source span.\n"
                        + string.Join("\n\n", result.Claims.Select((claim, index) => $"{index + 1}. {claim.Text}\n"
                            + string.Join("\n", claim.Citations.Select(DescribeCitation)))),
                    _ => "No answer claimed. Check source admission, question limits and qualified local runtime, or cancel.",
                });
                rows.ItemsSource = result.Outcome == LocalFileAnswerOutcome.Succeeded
                    ? result.Claims.SelectMany(claim => claim.Citations).Distinct().ToArray() : null;
                text.Text += "\nThis one-shot request is consumed. Review another question explicitly; no automatic retry or new session selection.";
                return result;
            }
            finally
            {
                busy = false;
                if (Current())
                {
                    review.IsEnabled = true;
                    if (interrupted)
                    {
                        text.Text = "No answer claimed. Prior answer work has finished; review another question explicitly.";
                    }
                }
            }
        }
        submit.Command = new AsyncCommand(async () =>
        {
            Interlocked.Increment(ref questionRevision);
            UpdateDisclosure();
            await Submit(reviewedTarget, () => true);
        }, exception =>
        {
            if (!Current()) { return; }
            Invalidate();
            Interlocked.Increment(ref questionRevision);
            reportFailure("Local file answer unavailable; no answer claimed. Failure type: " + exception.GetType().Name);
        });
        review.Click += (_, _) =>
        {
            if (busy || !consumed || !Current()) { return; }
            Interlocked.Increment(ref questionRevision);
            Invalidate();
            reviewedTarget = LocalContextSessionTarget.ReviewedFresh(sourceInput, HostRequest.Create(RequestOrigin.LocalUi));
            UpdateDisclosure();
            if (!Current()) { return; }
            consumed = false;
            interrupted = false;
            review.IsEnabled = false;
            submit.IsEnabled = true;
            text.Text = "Fresh review ready for this same immutable snapshot. Check the source and question, then explicitly request local use. "
                + "Nothing has been read again or sent to a model.";
        };
        var cancel = new Button { Content = "Cancel file answer and clear claims" };
        void CancelAnswer()
        {
            Interlocked.Increment(ref questionRevision);
            Invalidate();
            if (!Current()) { return; }
            interrupted = busy;
            text.Text = busy
                ? "Cancellation requested. No answer claimed. Waiting for current work to finish before a fresh review."
                : "File answer cleared. No answer claimed.";
        }
        cancel.Click += (_, _) => CancelAnswer();
        prepareVoiceAnswer = request =>
        {
            if (busy || !Current() || request.Source != source.Reference) { return false; }
            Invalidate();
            question.Text = request.Question;
            var captured = Interlocked.Increment(ref questionRevision);
            reviewedTarget = LocalContextSessionTarget.ReviewedFresh(sourceInput, HostRequest.Create(RequestOrigin.LocalUi));
            consumed = false;
            interrupted = false;
            submit.IsEnabled = true;
            review.IsEnabled = false;
            UpdateDisclosure(request.Target);
            bool VoiceCurrent() => Current() && captured == Volatile.Read(ref questionRevision);
            return request.TryBind(VoiceCurrent, () => Submit(request.Target, () => request.IsCurrent), CancelAnswer);
        };
        var panel = new StackPanel { Spacing = 4 };
        void UpdateDisclosure(LocalContextSessionTarget? displayedTarget = null) =>
            disclosure.Text = "ONE current immutable file only: " + DescribeItem(source) + "\n"
                + LocalContextSessionTarget.FreshSessionDisclosure + "\n"
                + $"Reviewed session: {(displayedTarget ?? reviewedTarget).Request.SessionId.Value:D}; one-shot task: {(displayedTarget ?? reviewedTarget).Request.TaskId.Value:D}.\n"
                + "Separate explicit request: send bounded exact excerpts and this question only to an admitted LOCAL model. "
                + LocalSourceRiskPolicy.Disclosure + " Source-use policy and qualified runtime must independently admit use. "
                + "No hosted fallback, retention, fresh read, folder expansion, tools or speech. Unavailable gates stay closed.";
        UpdateDisclosure();
        panel.Children.Add(disclosure);
        panel.Children.Add(question);
        panel.Children.Add(submit);
        panel.Children.Add(cancel);
        panel.Children.Add(review);
        panel.Children.Add(new ScrollViewer { Content = text, MaxHeight = 120 });
        panel.Children.Add(rows);
        panel.Children.Add(navigate);
        DockPanel.SetDock(panel, Dock.Bottom);
        body.Children.Insert(1, panel);
    }

    internal void FocusAnswer()
    {
        Activate();
        answerQuestion?.Focus();
    }

    internal bool PrepareVoiceAnswer(MainViewModel.LocalFileAnswerVoiceEventArgs request) =>
        prepareVoiceAnswer?.Invoke(request) == true;

    private void ClearAnswer()
    {
        prepareVoiceAnswer = null;
        answerSelection?.Dispose();
        answerSelection = null;
        if (answerQuestion is not null) { answerQuestion.Text = null; }
        if (answerText is not null) { answerText.Text = null; }
        if (answerCitations is not null) { answerCitations.ItemsSource = null; }
        answerQuestion = null;
        answerText = null;
        answerCitations = null;
    }
}
