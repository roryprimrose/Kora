using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Kora.Application.Hosting;
using Kora.Application.KnowledgeSources;
using Kora.Application.Presentation;
using Kora.Core.Context;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.KnowledgeSources;

internal sealed partial class KnowledgeSourcesView : IKnowledgeSourceQuestionVoiceTarget
{
    private readonly KnowledgeSourceAnswerWorkflow? answers;
    private readonly TextBox answerQuestion = new() { PlaceholderText = "Ask a question about the selected sources" };
    private readonly TextBlock answerStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox embeddingModels = new() { MinWidth = 240 };
    private readonly StackPanel answerLinks = new() { Spacing = 4 };
    private readonly StackPanel answerChoices = new() { Spacing = 4 };
    private readonly StackPanel answerSection = new() { Spacing = 6 };
    private readonly StackPanel semanticSection = new() { Spacing = 6 };
    private KnowledgeSourceAnswerReview? retrievedAnswer;
    private KnowledgeSourceAnswerReview? answerReview;
    private CancellationTokenSource? answerCancellation;
    private HostRequest? entryRequest;
    private Func<bool>? entryCurrent;
    private long answerEpoch;
    private bool answerVoiceRegistered;
    private string answerVoiceStatus = "Read the source answer in this view.";
    private Func<bool> answerCurrent = static () => false;

    private void BindAnswers()
    {
        Closed += (_, _) => host.UnbindKnowledgeSourceQuestionVoice(this);
        AutomationProperties.SetName(answerQuestion, "Question about the selected sources");
        AutomationProperties.SetName(answerStatus, "Answer status");
        answerSection.Children.Add(new TextBlock
        {
            Text = "Ask about the selected sources",
            FontWeight = FontWeight.SemiBold,
        });
        answerSection.Children.Add(answerQuestion);
        answerSection.Children.Add(new TextBlock
        {
            Text = "To ask a question, select one or two ready sources in the list (Ctrl+click to add a second). "
                + "Refresh, turn off, remove and open work on one source at a time.",
            TextWrapping = TextWrapping.Wrap,
        });
        answerSection.Children.Add(Button("Find excerpts", PrepareAnswerAsync));
        answerSection.Children.Add(semanticSection);
        semanticSection.Children.Add(new TextBlock
        {
            Text = "Optional Markdown search by meaning: load the installed models, select an embedding model, then choose "
                + "Find similar excerpts locally. This sends your question and all sections of the selected saved sources "
                + "to that model on this PC before excerpt review. It does not get an answer. "
                + "Vectors are discarded when the search finishes; no images are opened and no online fallback is used. "
                + "Only .md and .markdown sources are supported, with at most 256 sections. "
                + "Exact token budgeting is unavailable without a verified tokenizer; existing character and byte limits still apply.",
            TextWrapping = TextWrapping.Wrap,
        });
        semanticSection.Children.Add(Button("Load installed embedding model choices", async () =>
        {
            if (answers is null) { throw new InvalidOperationException("Local semantic search is unavailable."); }
            embeddingModels.ItemsSource = await answers.ListEmbeddingModelsAsync(lifetime.Token);
            embeddingModels.SelectedItem = null;
            answerStatus.Text = "Select an installed embedding model. Text-only and cloud models cannot be used for this search.";
        }));
        embeddingModels.ItemTemplate = new FuncDataTemplate<LocalMarkdownEmbeddingModel>((model, _) =>
            new TextBlock { Text = model?.Name ?? string.Empty });
        AutomationProperties.SetName(embeddingModels, "Local embedding model for Markdown search");
        embeddingModels.SelectionChanged += (_, _) => RetireAnswer();
        semanticSection.Children.Add(embeddingModels);
        semanticSection.Children.Add(Button("Find similar excerpts locally", () => PrepareAnswerAsync(
            embeddingModels.SelectedItem as LocalMarkdownEmbeddingModel
                ?? throw new InvalidOperationException("Load installed model choices and select a local embedding model first."))));
        answerSection.IsVisible = false;
        body.Children.Add(answerSection);
        body.Children.Add(answerStatus);
        body.Children.Add(answerChoices);
        body.Children.Add(answerLinks);
        answerQuestion.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty)
            {
                RetireAnswer();
                entryRequest = null;
                entryCurrent = null;
            }
        };
    }

    // Selection metadata only: deciding which controls apply never opens or reads a source.
    private void UpdateAnswerActions(KnowledgeSource[] selected)
    {
        answerSection.IsVisible = answers is not null && selected.Length is 1 or 2
            && selected.All(item => item.State == KnowledgeSourceState.Enabled);
        semanticSection.IsVisible = answerSection.IsVisible && selected.Any(item => item.Folder.Files.Any(file =>
            file.CanonicalPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            || file.CanonicalPath.EndsWith(".markdown", StringComparison.OrdinalIgnoreCase)));
    }

    internal Task OpenAnswerAsync(KnowledgeSourceAnswerCommand command, Func<bool> current)
    {
        var request = HostActivity.RequireCurrent().Request;
        return RunAsync(async () =>
        {
            if (!current() || !Eligible()) { throw new InvalidOperationException("Original source-answer input expired."); }
            await LoadAsync();
            if (!current() || !Eligible()) { throw new InvalidOperationException("Original source-answer input was revoked."); }
            var choices = ((IEnumerable<KnowledgeSource>)sources.ItemsSource!).Where(item =>
                item.State == KnowledgeSourceState.Enabled && string.Equals(item.Name, command.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
            sources.SelectedItems!.Clear();
            sources.SelectedItem = choices.Length == 1 ? choices[0] : null;
            answerQuestion.Text = command.Question;
            entryRequest = request;
            entryCurrent = current;
            answerStatus.Text = choices.Length == 1
                ? $"Source selected. Choose Find excerpts to see what {AssistantNameDisplay.Current.Name} will use before it answers."
                : "Couldn't find one ready source with that name. Select a source in the list, then choose Find excerpts.";
            Activate();
            if (!answerVoiceRegistered)
            {
                answerVoiceRegistered = true;
                host.BindKnowledgeSourceQuestionVoice(this);
            }
        });
    }

    private Task PrepareAnswerAsync() => PrepareAnswerAsync(null);

    private async Task PrepareAnswerAsync(LocalMarkdownEmbeddingModel? embeddingModel)
    {
        if (answers is null) { throw new InvalidOperationException("Named-source local answering is unavailable in this host."); }
        var selected = sources.SelectedItems!.Cast<KnowledgeSource>().ToArray();
        if (selected.Length is < 1 or > 2 || selected.Any(item => item.State != KnowledgeSourceState.Enabled))
        { throw new InvalidOperationException("Explicitly select one or two enabled source rows for this question."); }
        var question = answerQuestion.Text ?? string.Empty;
        var request = entryRequest ?? HostActivity.RequireCurrent().Request;
        var originalCurrent = entryCurrent ?? host.CaptureKnowledgeSourceAnswerEligibility(request.Origin);
        RetireAnswer();
        var generation = Interlocked.Read(ref answerEpoch);
        bool Current() => Eligible() && generation == Interlocked.Read(ref answerEpoch) && originalCurrent();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        answerCancellation = cancellation;
        try
        {
            answerStatus.Text = embeddingModel is null ? "Finding excerpts in the selected saved sources."
                : "Finding similar Markdown excerpts with the selected model on this PC. This does not get an answer.";
            using var activity = HostActivity.BeginRoot(request, HostActivityLayer.Application, HostOperation.Request);
            var prepared = embeddingModel is null
                ? await answers.PrepareAsync(selected, question, Current, cancellation.Token)
                : await answers.PrepareHybridAsync(selected, question, embeddingModel, Current, cancellation.Token);
            if (!Current()) { return; }
            answerReview = prepared.Review;
            activity.Complete(prepared.Review is not null || prepared.Outcome == LocalFileAnswerOutcome.NoEvidence
                ? HostOperationOutcome.Completed : HostOperationOutcome.Failed);
            if (prepared.Review is not { } exact)
            {
                answerStatus.Text = embeddingModel is not null && prepared.Outcome == LocalFileAnswerOutcome.Unavailable
                    ? "Semantic search did not finish. No answer was given. Select only Markdown sources with at most 256 sections "
                        + "and an installed local embedding model. Choose Find excerpts to search by words without a model."
                    : DescribeOutcome(prepared.Outcome) + " No answer was given.";
                return;
            }
            retrievedAnswer = exact;
            ShowAnswerChoices(exact, Current);
            ShowAnswerReview(exact, Current);
        }
        finally { answerCancellation = null; }
    }

    private void ShowAnswerChoices(KnowledgeSourceAnswerReview retrieved, Func<bool> current)
    {
        var candidates = new ListBox
        {
            MaxHeight = 240,
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle,
            ItemsSource = retrieved.RetrievedSearch.Citations,
            ItemTemplate = new FuncDataTemplate<LocalFileCitation>((citation, _) => new TextBlock
            {
                Text = citation is null ? string.Empty
                    : $"{retrieved.DescribeCitation(citation)}\n{citation.Excerpt}",
                TextWrapping = TextWrapping.Wrap,
            }),
        };
        AutomationProperties.SetName(candidates, "Excerpts to use; none selected at first");
        var chosen = Button("Use only chosen excerpts", () =>
        {
            if (!current() || !ReferenceEquals(retrievedAnswer, retrieved))
            { throw new InvalidOperationException("The named-source retrieval was revoked."); }
            var selected = retrieved.SelectEvidence(candidates.SelectedItems!.Cast<LocalFileCitation>().ToArray());
            ShowAnswerReview(selected, current);
            return Task.CompletedTask;
        });
        chosen.IsEnabled = false;
        candidates.SelectionChanged += (_, _) =>
        {
            if (!current() || !ReferenceEquals(retrievedAnswer, retrieved)) { return; }
            answerCancellation?.Cancel();
            retrieved.InvalidateSelection();
            answerReview = null;
            answerLinks.Children.Clear();
            preview.Text = null;
            answerStatus.Text = $"Selection changed. Choose Use only chosen excerpts to check them before {AssistantNameDisplay.Current.Name} answers.";
            chosen.IsEnabled = candidates.SelectedItems?.Count > 0;
        };
        answerChoices.Children.Add(new TextBlock
        {
            Text = "Optional: to use only some excerpts, select them below and choose Use only chosen excerpts. "
                + $"Otherwise {AssistantNameDisplay.Current.Name} uses all the excerpts shown. Highlighting text doesn't select it.",
            TextWrapping = TextWrapping.Wrap,
        });
        answerChoices.Children.Add(candidates);
        answerChoices.Children.Add(chosen);
    }

    private void ShowAnswerReview(KnowledgeSourceAnswerReview exact, Func<bool> current)
    {
        answerReview = exact;
        answerCurrent = current;
        answerLinks.Children.Clear();
        var omitted = exact.RetrievedSearch.Citations.Count - exact.Search.Citations.Count;
        answerStatus.Text = $"Check what {AssistantNameDisplay.Current.Name} will use to answer.\n" + string.Join("\n", exact.Sources.Select(item =>
            {
                var shown = exact.Search.Citations.Count(citation => exact.SourceFor(citation) == item);
                return $"{item.Source.Name}: {Count(shown, "excerpt")}" + (shown == 0 ? " (nothing relevant found)" : string.Empty);
            }))
            + "\n"
            + $"Question:\n{exact.Question}\n"
            + $"Using {Count(exact.Search.Citations.Count, "excerpt")} ({exact.ExcerptUtf8Bytes} bytes). "
            + (omitted > 0 ? $"You left out {omitted} of the excerpts found. " : string.Empty)
            + (exact.RetrievedSearch.Truncated ? "Some other matches weren't included.\n" : "\n")
            + string.Join("\n\n", exact.Search.Citations.Select(item =>
                $"{exact.DescribeCitation(item)}\n{item.Excerpt}"))
            + "\nThe answer comes from the AI model on this PC and uses only these excerpts. No tools or online services are used. "
            + $"Files may contain private information; {AssistantNameDisplay.Current.Name} checks for some, but can't catch everything.\n"
            + (answers!.RetainsConversation
                ? $"{AssistantNameDisplay.Current.Name} will save this question and its answer, with links to these excerpts, in a new Local context conversation. "
                    + "It's kept like the rest of your conversation history. The excerpts are only used for this answer."
                : $"{AssistantNameDisplay.Current.Name} will start a new Local context conversation for this answer. "
                    + "Only a record that it ran is kept; the excerpts and the answer aren't saved.")
            + $"\nChoose Get answer to continue. This expires at {LocalTimeDisplay.Format(exact.ExpiresAt)}.";
        answerLinks.Children.Add(Button("Get answer", () => GetSourceAnswerAsync(exact, current)));
    }

    private async Task GetSourceAnswerAsync(KnowledgeSourceAnswerReview exact, Func<bool> current)
        {
            if (!current() || !ReferenceEquals(answerReview, exact))
            { throw new InvalidOperationException("The exact named-source review was revoked."); }
            answerChoices.Children.Clear();
            answerLinks.Children.Clear();
            using var execution = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            answerCancellation = execution;
            try
            {
                var result = await answers!.AnswerAsync(exact, current, execution.Token);
                if (!current() || exact.IsRevoked || execution.IsCancellationRequested
                    || !ReferenceEquals(answerReview, exact)) { return; }
                answerStatus.Text = DescribeOutcome(result.Outcome) + " "
                    + (answers.RetainsConversation
                        ? result.Outcome is LocalFileAnswerOutcome.Succeeded or LocalFileAnswerOutcome.Unsupported
                            ? "The question and answer are saved in the new Local context conversation.\n"
                            : "No answer was saved. Check the Local context conversation to see what was kept before you try again.\n"
                        : "This answer isn't saved; it's only shown here until you close this page.\n")
                    + string.Join("\n\n", result.Claims.Select(claim => claim.Text));
                answerVoiceStatus = DescribeOutcome(result.Outcome) + " Read the result in the source answer view.";
                foreach (var citation in result.Claims.SelectMany(claim => claim.Citations).Distinct())
                {
                    var identity = exact.Sources.Count == 1 ? citation.DisplayIdentity
                        : $"{exact.SourceFor(citation).Source.Name}: {citation.DisplayIdentity}";
                    answerLinks.Children.Add(Button($"Show source: {identity}, line {citation.StartLine}", () =>
                    {
                        if (!current() || exact.IsRevoked || !ReferenceEquals(answerReview, exact))
                        { throw new InvalidOperationException("The retained answer citation is unavailable."); }
                        var span = exact.ResolveCitation(citation);
                        preview.Text = span.File.Text;
                        preview.SelectionStart = citation.Start;
                        preview.SelectionEnd = citation.Start + citation.Length;
                        preview.CaretIndex = citation.Start;
                        preview.Focus();
                        return Task.CompletedTask;
                    }));
                }
            }
            finally { answerCancellation = null; }
        }

    bool IKnowledgeSourceQuestionVoiceTarget.IsCurrent => answerVoiceRegistered && !disposed && presentation.IsPresented && Eligible();
    string IKnowledgeSourceQuestionVoiceTarget.Status => answerVoiceStatus;

    async Task<string> IKnowledgeSourceQuestionVoiceTarget.ExecuteVoiceAsync(
        KnowledgeSourceQuestionVoiceCommand command, Func<bool> admitted, CancellationToken token)
    {
        string? completed = null;
        await RunAsync(async () =>
        {
            token.ThrowIfCancellationRequested();
            if (!admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
            if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Open)
            {
                var source = Selected();
                RetirePresentation();
                var generation = epoch;
                opened = await (answers ?? throw new InvalidOperationException("Source answering is unavailable."))
                    .OpenSourceForQuestionAsync(source, () => Eligible() && admitted() && generation == epoch, lifetime.Token)
                    ?? throw new InvalidOperationException("The source did not open.");
                if (!admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
                openedSource = source;
                ShowFiles(opened);
                answerVoiceStatus = "Source opened. Its contents are shown in the source answer view.";
            }
            else if (command.Action == KnowledgeSourceQuestionVoiceCommand.Operation.Find)
            {
                answerQuestion.Text = command.Question;
                entryRequest = HostActivity.RequireCurrent().Request;
                entryCurrent = admitted;
                await PrepareAnswerAsync();
                answerVoiceStatus = answerReview is { } exact
                    ? $"{Count(exact.Search.Citations.Count, "excerpt")} found. Check them in the source answer view."
                    : answerStatus.Text ?? throw new InvalidOperationException("Source search did not complete.");
            }
            else { throw new InvalidOperationException("Open the source or find excerpts first."); }
            completed = answerVoiceStatus;
        }, RequestOrigin.ActivatedVoice);
        if (!admitted()) { throw new OperationCanceledException("Voice source admission changed."); }
        return completed ?? throw new InvalidOperationException("Source voice action did not complete.");
    }

    Task<string> IKnowledgeSourceQuestionVoiceTarget.PrepareVoiceAnswerAsync(Func<bool> admitted, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (running || answers is null || answerReview is not { } exact || !answerCurrent())
        { throw new InvalidOperationException("Find excerpts before asking for an answer."); }
        var original = answerCurrent;
        bool Current() => original() && admitted() && ReferenceEquals(answerReview, exact);
        answerCurrent = Current;
        return Task.FromResult(answers.PrepareVoiceAnswerReadback(exact, Current));
    }

    void IKnowledgeSourceQuestionVoiceTarget.CompleteVoiceReadback() =>
        answers!.CompleteVoiceAnswerReadback(answerReview
            ?? throw new InvalidOperationException("The question review was retired."));

    Task IKnowledgeSourceQuestionVoiceTarget.ConfirmVoiceAnswerAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var exact = answerReview ?? throw new InvalidOperationException("Find excerpts before asking for an answer.");
        answerVoiceStatus = "Source answer unconfirmed. Check the source answer view and conversation before trying again.";
        return RunAsync(() => GetSourceAnswerAsync(exact, answerCurrent), RequestOrigin.ActivatedVoice);
    }

    void IKnowledgeSourceQuestionVoiceTarget.CancelVoiceQuestion() => RetireAnswer();

    internal static string DescribeOutcome(LocalFileAnswerOutcome outcome) => outcome switch
    {
        LocalFileAnswerOutcome.Succeeded => "Answered.",
        LocalFileAnswerOutcome.Unsupported => "The sources don't answer this question.",
        LocalFileAnswerOutcome.NoEvidence => "Nothing in the sources matches this question.",
        LocalFileAnswerOutcome.InvalidQuestion => "That question cannot be used. Enter a nonempty question within the displayed question limits, then choose Find excerpts.",
        LocalFileAnswerOutcome.ContextLimit => "The question and excerpts are too long. Use fewer excerpts or a shorter question.",
        LocalFileAnswerOutcome.Denied => $"{AssistantNameDisplay.Current.Name} isn't allowed to use these files for an answer right now.",
        LocalFileAnswerOutcome.Stale => "This expired or the source changed. Find excerpts again.",
        LocalFileAnswerOutcome.Busy => $"{AssistantNameDisplay.Current.Name} is busy with another answer. Try again shortly.",
        LocalFileAnswerOutcome.Cancelled => "Cancelled.",
        LocalFileAnswerOutcome.SourceUseUnavailable => $"{AssistantNameDisplay.Current.Name} couldn't check that these files are safe to use.",
        LocalFileAnswerOutcome.InvalidResponse => "The AI's answer couldn't be checked against the sources, so it isn't shown.",
        _ => $"{AssistantNameDisplay.Current.Name} couldn't get an answer right now.",
    };

    private void RetireAnswer()
    {
        Interlocked.Increment(ref answerEpoch);
        answerCancellation?.Cancel();
        retrievedAnswer?.Revoke();
        retrievedAnswer = null;
        answerReview = null;
        answerStatus.Text = null;
        answerChoices.Children.Clear();
        answerLinks.Children.Clear();
    }
}
