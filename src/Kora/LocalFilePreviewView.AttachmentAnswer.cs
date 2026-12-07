using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Kora.Application.Hosting;
using Kora.Application.Infrastructure;
using Kora.Controls;
using Kora.Core.Conversation;
using Kora.Core.Storage;

namespace Kora;

internal sealed partial class LocalFilePreviewView
{
    private SessionAttachmentAnswerReview? attachmentAnswerReview;
    private CancellationTokenSource? attachmentAnswerCancellation;
    private Action? clearAttachmentAnswer;
    private DockPanel? attachmentAnswerBody;

    internal void ShowAttachmentAnswer(SessionFileAttachment source,
        Func<string, Func<bool>, CancellationToken, Task<SessionAttachmentAnswerReview>> prepare,
        Func<SessionAttachmentAnswerReview, Func<bool>, CancellationToken, Task<ConversationSubmissionReceipt>> submit,
        Func<bool> current, CancellationToken token)
    {
        if (attachmentAnswerBody is not { } body || findSource?.Reference != source.File.Reference)
        { throw new InvalidOperationException("The exact retained attachment must be displayed before answer review."); }
        var question = new TextBox { PlaceholderText = "Question about this exact retained source (bounded lexical terms)" };
        var evidence = new NamedTextBlock { TextWrapping = TextWrapping.Wrap };
        var status = new NamedTextBlock { TextWrapping = TextWrapping.Wrap };
        var reviewButton = new Button { Content = "Review exact evidence for this question" };
        var confirm = new Button { Content = "Consent once: answer locally and retain in this conversation", IsEnabled = false };
        var cancel = new Button { Content = "Cancel / clear attachment answer review" };
        var retired = false;
        var evidenceViewport = CreateReader(evidence, "Complete attachment question and evidence; scroll to review before separate consent");
        var statusViewport = CreateReader(status, "Attachment source-use disclosure, answer and exact retained references");
        AutomationProperties.SetName(question, "Question using only this exact session's retained attachment; no automatic model disclosure");
        AutomationProperties.SetName(evidence, "Complete admitted evidence excerpts and question for separate one-turn model-use consent");
        ScrollViewer CreateReader(NamedTextBlock text, string name)
        {
            var viewport = new ScrollViewer { Content = text, MaxHeight = 180, Focusable = true, IsTabStop = true };
            AutomationProperties.SetName(viewport, name);
            viewport.KeyDown += ReaderKeyDown;
            return viewport;
        }
        void ReaderKeyDown(object? sender, KeyEventArgs args)
        {
            if (sender is not ScrollViewer { IsFocused: true } viewport || args.KeyModifiers != KeyModifiers.None
                || !current() || retired || !ReferenceEquals(attachmentAnswerBody, body))
            { return; }
            if (args.Key == Key.Home) { viewport.ScrollToHome(); }
            else if (args.Key == Key.End) { viewport.ScrollToEnd(); }
            else { return; }
            args.Handled = true;
        }
        void Clear()
        {
            attachmentAnswerCancellation?.Cancel();
            attachmentAnswerCancellation?.Dispose();
            attachmentAnswerCancellation = null;
            attachmentAnswerReview?.Dispose();
            attachmentAnswerReview = null;
            confirm.IsEnabled = false;
            evidence.Text = null;
            status.Text = null;
        }
        clearAttachmentAnswer = () =>
        {
            retired = true;
            foreach (var viewport in new[] { evidenceViewport, statusViewport })
            {
                viewport.KeyDown -= ReaderKeyDown;
                viewport.IsEnabled = false;
                viewport.Focusable = false;
                viewport.IsTabStop = false;
            }
            Clear();
            question.Text = null;
        };
        question.TextChanged += (_, _) => Clear();
        cancel.Click += (_, _) => Clear();
        reviewButton.Command = new AsyncCommand(async () =>
        {
            Clear();
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
            attachmentAnswerCancellation = cancellation;
            bool Live() => current() && ReferenceEquals(attachmentAnswerCancellation, cancellation)
                && !cancellation.IsCancellationRequested;
            var review = await prepare(question.Text ?? string.Empty, Live, cancellation.Token);
            if (!Live()) { review.Dispose(); return; }
            attachmentAnswerReview = review;
            evidence.Text = "Question:\n" + review.Question + "\n\nExact lexical evidence (no dropped matching chunks):\n"
                + string.Join("\n\n", review.Evidence.Citations.Select(citation =>
                    $"{citation.StartLine}:{citation.StartColumn}-{citation.EndLine}:{citation.EndColumn}\n{citation.Excerpt}"));
            status.Text = "Review every excerpt above. Separate consent sends only this question and these excerpts to one allowed on-device model turn, with no tools. "
                + "The question and checked answer/references are saved in this exact conversation under its existing retention and Keep policy. "
                + "Permission to store the copy did not approve this disclosure. The original file is not reopened. No online fallback or tools. "
                + Kora.Core.Context.LocalSourceRiskPolicy.Disclosure + " Runtimes that do not meet their required checks stay unavailable.";
            confirm.IsEnabled = true;
        }, exception =>
        {
            Clear();
            if (current()) { status.Text = OperationUnconfirmed; ReportFailure(exception, OperationUnconfirmed); }
        });
        confirm.Command = new AsyncCommand(async () =>
        {
            var review = attachmentAnswerReview ?? throw new InvalidOperationException("Review exact evidence first.");
            var cancellation = attachmentAnswerCancellation ?? throw new InvalidOperationException("The review was revoked.");
            bool Live() => current() && ReferenceEquals(attachmentAnswerReview, review)
                && ReferenceEquals(attachmentAnswerCancellation, cancellation) && !cancellation.IsCancellationRequested;
            confirm.IsEnabled = false;
            reviewButton.IsEnabled = false;
            question.IsReadOnly = true;
            try
            {
                var receipt = await submit(review, Live, cancellation.Token);
                if (!Live()) { return; }
                evidence.Text = null;
                status.Text = receipt.Message.AssistantResponse?.Body
                    ?? $"No answer retained. HOST {receipt.Message.Outcome} / {receipt.Message.Reason}.";
                status.Text += "\nOne-shot consent consumed. It will not repeat automatically. Read the exact conversation for durable status.";
            }
            finally
            {
                review.Dispose();
                if (current()) { question.IsReadOnly = false; reviewButton.IsEnabled = true; }
            }
        }, exception =>
        {
            Clear();
            if (current())
            {
                status.Text = OperationUnconfirmed;
                ReportFailure(exception, OperationUnconfirmed);
            }
        });
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new NamedTextBlock
        {
            Text = "Answer using only this session's saved attachment. Inspect its fixed source snapshot, enter a question, review the allowed excerpts, then separately consent to using them.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(question);
        panel.Children.Add(reviewButton);
        panel.Children.Add(evidenceViewport);
        panel.Children.Add(confirm);
        panel.Children.Add(cancel);
        panel.Children.Add(statusViewport);
        DockPanel.SetDock(panel, Dock.Bottom);
        body.Children.Insert(1, panel);
    }

    private void ClearAttachmentAnswer()
    {
        clearAttachmentAnswer?.Invoke();
        clearAttachmentAnswer = null;
        attachmentAnswerBody = null;
    }
}
