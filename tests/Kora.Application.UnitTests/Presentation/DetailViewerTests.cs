using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Context;
using Kora.Core.Dependencies;
using Kora.Core.Presentation;

namespace Kora.Application.UnitTests.Presentation;

[Collection("Host tracing")]
public sealed partial class DetailViewerTests
{
    [Fact]
    public void UnknownAnswerContextDetailsExposeOnlyMetadataNotTheSeparatelyRetainedAssistantBody()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var provenance = new Kora.Core.Dependencies.ModelTurnProvenance(new(Guid.NewGuid()), request,
            Kora.Core.Dependencies.ModelProviderSelection.OllamaCandidate);
        var message = new Kora.Core.Conversation.ConversationMessage(request, new(1), 1, 3, DateTimeOffset.UnixEpoch,
            "private original USER marker", Kora.Core.Dependencies.ModelTurnOutcome.Succeeded,
            Kora.Core.Dependencies.ModelTurnReason.ProviderOutcome)
        {
            Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
            AssistantResponse = new(provenance, "private retained ASSISTANT marker"),
        };
        var content = new AdmittedDetailContent(Kora.Core.Conversation.AnswerContextInspection.Reference(message),
            DetailContentKind.PlainText, DetailContentOrigin.RetainedAnswerContext,
            DetailSensitivity.DisclosureConfirmationRequired, "What Kora used for this answer",
            "Private historical metadata", Kora.Core.Conversation.AnswerContextInspection.Describe(message),
            conversationMessage: message);
        var state = new DetailViewerState(content, () => true);
        state.ActiveText.Should().Contain("Unknown / not recorded").And.NotContain(message.Body)
            .And.NotContain(message.AssistantResponse.Body);
        state.AssistantText.Should().BeEmpty("metadata inspection does not admit the answer body as secondary chrome");
        state.HostText.Should().Be("Status: Answer received.").And.NotContain(message.AssistantResponse.Body);
        state.CanInteractWithFinalDocument.Should().BeFalse();
        state.TryGetCopySource(true, true, out _).Should().BeFalse();
        state.TryGetCopySelection(true, true, 0, 8, out _).Should().BeFalse();
    }

    [Fact]
    public void FullAssistantDetailsKeepFindOnTheAnswerWithoutGainingClipboardAuthority()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var provenance = new Kora.Core.Dependencies.ModelTurnProvenance(new(Guid.NewGuid()), request,
            Kora.Core.Dependencies.ModelProviderSelection.OllamaCandidate);
        var message = new Kora.Core.Conversation.ConversationMessage(request, new(1), 1, 3, DateTimeOffset.UnixEpoch,
            "original USER", Kora.Core.Dependencies.ModelTurnOutcome.Succeeded, Kora.Core.Dependencies.ModelTurnReason.ProviderOutcome)
        {
            Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
            AssistantResponse = new(provenance, "complete assistant needle"),
        };
        var content = new AdmittedDetailContent(new(new(provenance.Turn.Value), 3), DetailContentKind.Markdown,
            DetailContentOrigin.RetainedAssistant, DetailSensitivity.DisclosureConfirmationRequired,
            "Full answer", "Private retained assistant", message.AssistantResponse.Body, conversationMessage: message);
        var state = new DetailViewerState(content);
        state.ActiveText.Should().Be(message.AssistantResponse.Body);
        state.Find("needle", SnapshotFindDirection.First).Should().BeTrue();
        state.TryGetCopySource(true, true, out _).Should().BeFalse();
        state.TryGetCopySelection(true, true, 0, 8, out _).Should().BeFalse();
    }

    [Fact]
    public void GenuineAssistantAnswerRemainsSeparateFromOriginalSourceHostFindAndClipboardAndIsClearedOnRevocation()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var provenance = new Kora.Core.Dependencies.ModelTurnProvenance(new(Guid.NewGuid()), request,
            Kora.Core.Dependencies.ModelProviderSelection.OllamaCandidate);
        var message = new Kora.Core.Conversation.ConversationMessage(request, new(1), 1, 3, DateTimeOffset.UnixEpoch,
            "original USER only", Kora.Core.Dependencies.ModelTurnOutcome.Succeeded, Kora.Core.Dependencies.ModelTurnReason.ProviderOutcome)
        {
            Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
            AssistantResponse = new(provenance, "genuine ASSISTANT only"),
        };
        var content = new AdmittedDetailContent(new(new(request.RequestId.Value), 3), DetailContentKind.PlainText,
            DetailContentOrigin.RetainedConversation, DetailSensitivity.DisclosureConfirmationRequired,
            "Original USER / separate ASSISTANT", "Exact retained original and separately finalized answer", message.Body,
            conversationMessage: message);
        var live = true;
        var state = new DetailViewerState(content, () => live);
        state.ActiveText.Should().Be(message.Body);
        state.AssistantText.Should().Be("genuine ASSISTANT only");
        state.HostText.Should().Be("Status: Answer received.").And.NotContain("genuine ASSISTANT only");
        state.TryGetCopySource(true, true, out _).Should().BeFalse();
        state.Find("only", SnapshotFindDirection.First).Should().BeTrue();
        state.MatchCount.Should().Be(1, "only the original USER body is counted, not the separately visible ASSISTANT");
        state.Find("ASSISTANT", SnapshotFindDirection.First).Should().BeFalse();
        state.MatchCount.Should().Be(0, "neither the assistant body nor the title enters USER Find");
        state.SetFindHost(true);
        state.MatchCount.Should().BeNull();
        state.FindText.Should().NotContain("genuine ASSISTANT only");
        state.Find("only", SnapshotFindDirection.First).Should().BeFalse();
        state.MatchCount.Should().Be(0);
        state.Find("Answer received", SnapshotFindDirection.First).Should().BeTrue();
        state.MatchCount.Should().Be(1, "the request status reports the outcome once");
        state.MatchOrdinal.Should().Be(1);
        state.SetFindHost(false);
        state.MatchCount.Should().BeNull();
        state.Find("Answer received", SnapshotFindDirection.First).Should().BeFalse();
        state.MatchCount.Should().Be(0);
        live = false;
        state.AssistantText.Should().BeEmpty();
        state.ActiveText.Should().BeEmpty();
        state.HostText.Should().BeEmpty();
        state.Content.Should().BeNull();
        state.MatchCount.Should().BeNull();
        state.MatchOrdinal.Should().BeNull();
    }

    [Fact]
    public void RetainedConversationDetailsDoNotGrantExactSourceOrSelectionDisclosure()
    {
        var message = new Kora.Core.Conversation.ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi),
            new(1), 1, 1, DateTimeOffset.UnixEpoch, "exact retained USER", null, null);
        var content = new AdmittedDetailContent(new(new(message.Request.RequestId.Value), 1),
            DetailContentKind.PlainText, DetailContentOrigin.RetainedConversation,
            DetailSensitivity.DisclosureConfirmationRequired, "Original USER", "Private retained original",
            message.Body, conversationMessage: message);
        var state = new DetailViewerState(content);
        state.TryGetCopySource(true, true, out var source).Should().BeFalse();
        source.Should().BeNull();
        state.TryGetCopySelection(true, true, 0, 5, out var selection).Should().BeFalse();
        selection.Should().BeNull();
        state.Status.Should().Contain("do not grant clipboard");
        state.ActiveText.Should().Be(message.Body);
        state.AssistantText.Should().BeEmpty();
    }
    [Fact]
    public void Reopening_exact_reference_reuses_state_but_new_revision_is_separate()
    {
        var registry = new DetailViewerRegistry();
        var item = Item();
        new DetailViewerState(item).AssistantText.Should().BeEmpty();
        var first = registry.Open(item, true);
        registry.Open(item, true).Should().BeSameAs(first);
        var revision = Item(reference: new(item.Reference.ItemId, 2), source: "new answer");
        var second = registry.Open(revision, true);
        second.Should().NotBeSameAs(first);
        first.Content.Should().BeSameAs(item);
        second.Content.Should().BeSameAs(revision);
        first.Reference.Should().Be(item.Reference);
    }

    [Fact]
    public void Same_reference_with_changed_source_fails_instead_of_replacing()
    {
        var registry = new DetailViewerRegistry();
        var item = Item();
        registry.Open(item, true);
        var replace = () => registry.Open(Item(reference: item.Reference, source: "replacement"), true);
        replace.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Privacy_unknown_and_closed_host_gate_fail_closed_even_for_existing_reference()
    {
        var registry = new DetailViewerRegistry();
        var item = Item();
        registry.Open(item, true);
        var open = () => registry.Open(item, false);
        open.Should().Throw<InvalidOperationException>();
        var missing = () => registry.Open(null!, true);
        missing.Should().Throw<ArgumentNullException>();
        var missingState = () => new DetailViewerState(null!);
        missingState.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Open_viewers_have_a_measured_bound_without_rejecting_activation()
    {
        var registry = new DetailViewerRegistry();
        var first = Item();
        registry.Open(first, true);
        for (var index = 1; index < NativeDetailProfile.MaximumOpenViewers; index++)
        {
            registry.Open(Item(), true);
        }
        registry.Open(first, true).Content.Should().BeSameAs(first);
        var overflow = () => registry.Open(Item(), true);
        overflow.Should().Throw<InvalidOperationException>().WithMessage("*Eight*");
        registry.Close(first.Reference);
        registry.Open(Item(), true);
    }

    [Fact]
    public void Closing_is_presentation_only_and_late_render_cannot_restore_content()
    {
        var registry = new DetailViewerRegistry();
        var item = Item();
        var viewer = registry.Open(item, true);
        var generation = viewer.Generation;
        viewer.CompleteRender(generation, "semantic text", "Rendered.", false).Should().BeTrue();
        registry.Close(item.Reference);
        registry.Close(item.Reference);
        viewer.CompleteRender(generation, "late private answer", "Rendered.", false).Should().BeFalse();
        viewer.Content.Should().BeNull();
        viewer.ActiveText.Should().BeEmpty();
        viewer.RenderState.Should().Be(DetailRenderState.Closed);
        viewer.Generation.Should().BeGreaterThan(generation);
        viewer.Status.Should().Contain("work were not changed");
        item.Source.Should().Be("source");
        registry.Open(item, true).Should().NotBeSameAs(viewer);
    }

    [Fact]
    public void Explicit_privacy_cleanup_forgets_all_private_sources_search_and_render_generations()
    {
        var registry = new DetailViewerRegistry();
        var first = registry.Open(Item(sensitivity: DetailSensitivity.Private), true);
        var second = registry.Open(Item(), true);
        first.Search("source").Should().BeTrue();
        registry.ClearForPrivacy();
        registry.ClearForPrivacy();
        first.ActiveText.Should().BeEmpty();
        first.SearchQuery.Should().BeEmpty();
        first.MatchStart.Should().Be(-1);
        first.MatchLength.Should().Be(0);
        second.Content.Should().BeNull();
        first.Search("source").Should().BeFalse();
        first.SetSource(true);
        first.TryGetCopySource(true, true, out var text).Should().BeFalse();
        text.Should().BeNull();
    }

    [Fact]
    public void Externally_closed_state_cannot_be_reused_as_live_source()
    {
        var registry = new DetailViewerRegistry();
        var item = Item();
        registry.Open(item, true).Close();
        var open = () => registry.Open(item, true);
        open.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Render_result_is_exact_generation_bound_and_source_toggle_does_not_change_identity()
    {
        var item = Item(source: "# Heading\r\n\r\n**text**");
        var viewer = new DetailViewerState(item);
        var changes = new List<string?>();
        viewer.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        viewer.RenderState.Should().Be(DetailRenderState.Rendering);
        viewer.ActiveText.Should().Be(item.Source);
        viewer.IsSource.Should().BeFalse();
        viewer.CompleteRender(2, "late", "Late.", false).Should().BeFalse();
        viewer.CompleteRender(viewer.Generation, "Heading\n\ntext", "Native rendering.", false).Should().BeTrue();
        viewer.RenderState.Should().Be(DetailRenderState.Rendered);
        viewer.ActiveText.Should().Be("Heading\n\ntext");
        viewer.SetSource(true);
        viewer.IsSource.Should().BeTrue();
        viewer.ActiveText.Should().Be(item.Source);
        viewer.SetSource(false);
        viewer.ActiveText.Should().Be("Heading\n\ntext");
        viewer.Content.Should().BeSameAs(item);
        changes.Should().Contain(nameof(DetailViewerState.ActiveText));
        changes.Should().Contain(nameof(DetailViewerState.RenderState));
    }

    [Fact]
    public void Renderer_failure_or_missing_renderer_exposes_complete_labelled_source()
    {
        var viewer = new DetailViewerState(Item(source: "<script>approve()</script>"));
        viewer.CompleteRender(viewer.Generation, string.Empty,
            "Renderer unavailable; exact source fallback.", true).Should().BeTrue();
        viewer.RenderState.Should().Be(DetailRenderState.SourceFallback);
        viewer.Status.Should().Contain("unavailable");
        viewer.ActiveText.Should().Be("<script>approve()</script>");
        viewer.SetSource(true);
        viewer.ActiveText.Should().Be("<script>approve()</script>");
    }

    [Fact]
    public void Semantic_projection_cannot_create_an_unbounded_text_buffer()
    {
        var viewer = new DetailViewerState(Item());
        viewer.CompleteRender(1, new('s', NativeDetailProfile.MaximumUtf8Bytes), "At bound.", false);
        var oversized = () => viewer.CompleteRender(1, new('s', NativeDetailProfile.MaximumUtf8Bytes + 1), "Too large.", false);
        oversized.Should().Throw<InvalidDataException>();
        var oversizedUtf8 = () => viewer.CompleteRender(1, new('é', NativeDetailProfile.MaximumUtf8Bytes / 2 + 1), "Too large.", false);
        oversizedUtf8.Should().Throw<InvalidDataException>();
        var emptySemantic = () => viewer.CompleteRender(1, string.Empty, "Empty semantic result.", false);
        emptySemantic.Should().Throw<InvalidDataException>();
        var nullText = () => viewer.CompleteRender(1, null!, "Error.", true);
        nullText.Should().Throw<ArgumentNullException>();
        var emptyMessage = () => viewer.CompleteRender(1, "text", "", false);
        emptyMessage.Should().Throw<ArgumentException>();
        var emptyStatus = () => viewer.ReportStatus("");
        emptyStatus.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Literal_navigation_preserves_case_and_direction_without_wrap_or_activity_changes()
    {
        var viewer = new DetailViewerState(Item(source: "a SOURCE b source source"));
        viewer.Search("source").Should().BeTrue();
        viewer.MatchStart.Should().Be(11);
        viewer.MatchLength.Should().Be(6);
        viewer.Search("source").Should().BeTrue();
        viewer.MatchStart.Should().Be(18);
        viewer.Search("source").Should().BeFalse();
        viewer.MatchStart.Should().Be(-1);
        viewer.Status.Should().Contain("no wrap");
        viewer.Search("source", backwards: true).Should().BeTrue();
        viewer.MatchStart.Should().Be(11);
        viewer.Search("source", backwards: true).Should().BeFalse();
        viewer.Search("missing", backwards: true).Should().BeFalse();
        viewer.Search("missing").Should().BeFalse();
        viewer.Status.Should().Be("No literal match in this exact admitted text.");
        viewer.Search("").Should().BeFalse();
        viewer.Search("a", backwards: true).Should().BeTrue();
        viewer.MatchStart.Should().Be(0);
        viewer.Search("a", backwards: true).Should().BeFalse();
        viewer.Content!.Source.Should().Be("a SOURCE b source source");
    }

    [Fact]
    public void Search_rejects_overlength_query_visibly_and_retires_current_selection()
    {
        var viewer = new DetailViewerState(Item(source: new('s', 256)));
        viewer.Search(new('s', 256)).Should().BeTrue();
        viewer.Search(new('s', 257)).Should().BeFalse();
        viewer.Status.Should().Contain("Nothing was shortened");
        viewer.MatchLength.Should().Be(0);
        var nullQuery = () => viewer.Search(null!);
        nullQuery.Should().Throw<ArgumentNullException>();
        viewer.CompleteRender(1, "Rendered semantic text.", "Rendered.", false);
        viewer.Search("absent").Should().BeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("alpha\nalpha")]
    [InlineData("\u202ealpha")]
    [InlineData("surrogate")]
    public void Invalid_literal_queries_are_rejected_without_shortening(string query)
    {
        if (string.Equals(query, "surrogate", StringComparison.Ordinal)) { query = new string('\ud800', 1); }
        var viewer = new DetailViewerState(Item(source: "alpha alpha"));
        viewer.Find(query, SnapshotFindDirection.First).Should().BeFalse();
        viewer.SearchQuery.Should().Be(query);
        viewer.Status.Should().Contain("Enter a nonempty, single-line Find query").And.Contain("Nothing was shortened");
        viewer.CanNavigateFind.Should().BeFalse();
    }

    [Fact]
    public void Find_bounds_edits_cancel_clear_render_and_source_changes_retire_cursor()
    {
        var viewer = new DetailViewerState(Item(source: new('é', 256)));
        viewer.Find(new('é', 256), SnapshotFindDirection.First).Should().BeTrue();
        viewer.Find(new('界', 171), SnapshotFindDirection.First).Should().BeFalse();
        viewer.Find("é", SnapshotFindDirection.Next).Should().BeFalse();
        viewer.Status.Should().Contain("choose Find first");
        viewer.Find("é", SnapshotFindDirection.First).Should().BeTrue();
        viewer.CancelFind();
        viewer.SearchQuery.Should().Be("é");
        viewer.CanNavigateFind.Should().BeFalse();
        viewer.CancelFind(clearQuery: true);
        viewer.SearchQuery.Should().BeEmpty();
        viewer.EditFindQuery("new");
        viewer.SetSource(true);
        viewer.SearchQuery.Should().BeEmpty();
        viewer.Find("é", SnapshotFindDirection.First).Should().BeTrue();
        viewer.CompleteRender(viewer.Generation, "semantic", "Rendered.", false).Should().BeTrue();
        viewer.MatchStart.Should().Be(-1);
        viewer.SetSource(false);
        viewer.Find("semantic", SnapshotFindDirection.First).Should().BeTrue();
        viewer.SetFindHost(true);
        viewer.FindHost.Should().BeFalse();
        viewer.Status.Should().Contain("no request status");
        viewer.HostText.Should().BeEmpty();
        viewer.Find("semantic", SnapshotFindDirection.First).Should().BeTrue();
        var invalidDirection = () => viewer.Find("semantic", (SnapshotFindDirection)99);
        invalidDirection.Should().Throw<ArgumentOutOfRangeException>();
        var nullQuery = () => viewer.EditFindQuery(null!);
        nullQuery.Should().Throw<ArgumentNullException>();
        var nullFind = () => viewer.Find(null!, SnapshotFindDirection.First);
        nullFind.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Typed_host_is_separate_and_closed_or_invalidated_snapshots_cannot_disclose()
    {
        var message = new Kora.Core.Conversation.ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi),
            new(1), 1, 1, DateTimeOffset.UnixEpoch, "exact USER\r\nalpha alpha", null, null);
        var content = new AdmittedDetailContent(new(new(message.Request.RequestId.Value), 1),
            DetailContentKind.PlainText, DetailContentOrigin.RetainedConversation,
            DetailSensitivity.DisclosureConfirmationRequired, "Original USER", "Private retained original",
            message.Body, conversationMessage: message);
        var allowed = true;
        var viewer = new DetailViewerState(content, () => allowed);
        viewer.Find("Check work", SnapshotFindDirection.First).Should().BeFalse();
        viewer.SetFindHost(true);
        viewer.FindHost.Should().BeTrue();
        viewer.FindText.Should().Be(viewer.HostText);
        viewer.HostText.Should().Contain("No reply recorded yet.");
        viewer.Find("Check work", SnapshotFindDirection.First).Should().BeTrue();
        viewer.ActiveText.Should().Be(message.Body);
        viewer.TryGetCopySource(true, true, out _).Should().BeFalse();
        viewer.SetFindHost(false);
        viewer.FindText.Should().Be(message.Body);
        viewer.Find("alpha", SnapshotFindDirection.First).Should().BeTrue();
        allowed = false;
        viewer.Find("alpha", SnapshotFindDirection.Next).Should().BeFalse();
        viewer.HostText.Should().BeEmpty();
        viewer.SearchQuery.Should().BeEmpty();
        viewer.MatchStart.Should().Be(-1);
        viewer.CanNavigateFind.Should().BeFalse();
        viewer.SetFindHost(true);
        viewer.EditFindQuery("late");
        viewer.CancelFind();
        viewer.FindText.Should().BeEmpty();
        viewer.RenderState.Should().Be(DetailRenderState.Closed);
    }

    [Fact]
    public void Final_find_publication_rechecks_admission_and_late_callbacks_cannot_restore()
    {
        var reads = 0;
        var viewer = new DetailViewerState(Item(source: "alpha"), () => ++reads < 4);
        viewer.Find("alpha", SnapshotFindDirection.First).Should().BeFalse();
        viewer.Content.Should().BeNull();
        viewer.MatchLength.Should().Be(0);
    }

    [Fact]
    public void Find_gate_does_not_expand_copy_policy_and_revokes_failed_source_admission()
    {
        var allowed = true;
        var viewer = new DetailViewerState(Item(source: "alpha"), findAdmission: () => allowed);
        viewer.Find("alpha", SnapshotFindDirection.First).Should().BeTrue();
        allowed = false;
        viewer.FindAvailable.Should().BeFalse();
        viewer.Content.Should().BeNull();
        viewer.Find("alpha", SnapshotFindDirection.First).Should().BeFalse();
    }

    [Fact]
    public void Terminal_host_observation_is_exact_separate_text_and_find_publication_can_be_revoked()
    {
        var message = new Kora.Core.Conversation.ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi),
            new(1), 1, 2, DateTimeOffset.UnixEpoch, "exact USER",
            Kora.Core.Dependencies.ModelTurnOutcome.Unavailable, Kora.Core.Dependencies.ModelTurnReason.UnregisteredModel);
        var content = new AdmittedDetailContent(new(new(message.Request.RequestId.Value), 2),
            DetailContentKind.PlainText, DetailContentOrigin.RetainedConversation,
            DetailSensitivity.DisclosureConfirmationRequired, "Original USER", "Private retained original",
            message.Body, conversationMessage: message);
        var allowed = true;
        var viewer = new DetailViewerState(content, findAdmission: () => allowed);
        viewer.HostText.Should().Contain("selected model wasn't available").And.Contain("Settings > Models");
        viewer.SetFindHost(true);
        viewer.PropertyChanged += (_, args) =>
        {
            if (string.Equals(args.PropertyName, nameof(DetailViewerState.CanNavigateFind), StringComparison.Ordinal)
                && viewer.MatchStart >= 0) { allowed = false; }
        };
        viewer.Find("Settings > Models", SnapshotFindDirection.First).Should().BeFalse();
        viewer.Content.Should().BeNull();
        viewer.HostText.Should().BeEmpty();
    }

    [Fact]
    public void TimeoutReportsOnlyTheRecordedOutcomeInBothConversationViews()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var message = new Kora.Core.Conversation.ConversationMessage(request, new(1), 1, 3, DateTimeOffset.UnixEpoch,
            "private original message", ModelTurnOutcome.TimedOut, ModelTurnReason.DeadlineExceeded)
        {
            Version = 2, Execution = new(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate),
            ExecutionMetadataRevision = 0,
        };
        ConversationMessageStatus.Describe(message).Should().Be("The request timed out.");
        ConversationMessageStatus.Describe(message, ConversationActivityRoute.ThroughWorkbench).Should().Be("The request timed out.");
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, "cancelled")]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.HostInterrupted, "interrupted")]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, "unknown")]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, "unknown", false, false)]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.ProviderOutcome, "may have reached the model", true)]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse, "reply couldn't be verified")]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.ToolResultRejected, "tool result couldn't be used")]
    public void DispatchedMessagesNeverSuggestAnUnconfirmedRequestCanBeRepeated(ModelTurnOutcome outcome,
        ModelTurnReason reason, string explanation, bool copilot = false, bool executionRecorded = true)
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var message = new Kora.Core.Conversation.ConversationMessage(request, new(1), 1, executionRecorded ? 3 : 2,
            DateTimeOffset.UnixEpoch, "private original message", outcome, reason)
        {
            Version = executionRecorded ? 2 : 1,
            Execution = executionRecorded ? new(new(Guid.NewGuid()), request,
                copilot ? ModelProviderSelection.CopilotCandidate : ModelProviderSelection.OllamaCandidate) : null,
            ExecutionMetadataRevision = executionRecorded ? 0 : null,
        };
        message.Validate();
        var status = ConversationMessageStatus.Describe(message);
        status.Should().Contain(explanation).And.Contain(copilot ? "Don't resend this request" : "Check work before sending another request")
            .And.NotContain("try again").And.NotContain(message.Body).And.NotContain(reason.ToString());
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Cancelled, ModelTurnReason.CallerCancelled, "The request was cancelled.")]
    [InlineData(ModelTurnOutcome.AuthenticationRequired, ModelTurnReason.ProviderOutcome, "Settings > Models to sign in")]
    [InlineData(ModelTurnOutcome.QuotaExceeded, ModelTurnReason.ProviderOutcome, "usage limit")]
    [InlineData(ModelTurnOutcome.DeniedEgress, ModelTurnReason.ContextMismatch, "Sending the requested data was blocked")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderBusy, "service was busy")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.CopilotSessionUnavailable, "Not sent. Kora couldn't start a GitHub Copilot session")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.SavedAccountUnavailable, "sign-in")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderCatalogueExpired, "Refresh the service")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.SavedOptionUnavailable, "Choose an available model")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderDisabled, "turned off")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.SessionNotAdmitted, "permission to continue")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderOutcome, "No answer was available")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.ContextExpired, "expired before it was sent")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.ContextMissing, "missing or had changed")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.EnvelopeLimitExceeded, "request was too large")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.PolicyChanged, "rules changed")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.LocalEvidenceNotDisclosable, "sharing restricted information")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.ToolUseNotPermitted, "couldn't use the tool")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.ToolLoopBudgetExceeded, "tool use limit")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.ToolResultRejected, "tool result couldn't be used")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.InvalidProviderResponse, "reply couldn't be verified")]
    [InlineData(ModelTurnOutcome.Denied, ModelTurnReason.ProviderOutcome, "request was blocked")]
    public void RequestStatusExplainsTheRecordedOutcomeWithoutShowingCodes(ModelTurnOutcome outcome, ModelTurnReason reason,
        string explanation)
    {
        var message = new Kora.Core.Conversation.ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi),
            new(1), 1, 2, DateTimeOffset.UnixEpoch, "private original message", outcome, reason) { OrdinaryText = true };
        ConversationMessageStatus.Describe(message).Should().Contain(explanation).And.NotContain(reason.ToString())
            .And.NotContain(message.Body);
        if (reason == ModelTurnReason.ContextExpired)
        {
            ConversationMessageStatus.Describe(message with { OrdinaryText = false }).Should()
                .Contain("information needed").And.NotContain("before it was sent");
            ConversationMessageStatus.Describe(message with
            {
                Version = 2, Revision = 3, ExecutionMetadataRevision = 0,
                Execution = new(new(Guid.NewGuid()), message.Request, ModelProviderSelection.OllamaCandidate),
            }).Should().Contain("information needed").And.NotContain("before it was sent");
            ConversationMessageStatus.Describe(message with { Outcome = ModelTurnOutcome.Unavailable }).Should()
                .NotContain("before it was sent");
        }
    }

    [Theory]
    [InlineData(ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse, "choose Check work before sending another request")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderBusy, "choose Check work to see what's running")]
    [InlineData(ModelTurnOutcome.Unavailable, ModelTurnReason.ProviderOutcome, "choose Read activity to check what happened")]
    public void SmallConversationViewNamesTheWorkbenchRouteToActivity(ModelTurnOutcome outcome, ModelTurnReason reason,
        string action)
    {
        var message = new Kora.Core.Conversation.ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi),
            new(1), 1, 2, DateTimeOffset.UnixEpoch, "private original message", outcome, reason);
        var full = ConversationMessageStatus.Describe(message);
        var small = ConversationMessageStatus.Describe(message, ConversationActivityRoute.ThroughWorkbench);
        full.Should().Contain("Open Activity and " + action).And.NotContain("workbench");
        small.Should().Contain("Open the workbench, then open Activity and " + action)
            .And.NotContain(message.Body).And.NotContain(reason.ToString());
        small.Replace("Open the workbench, then open Activity", "Open Activity", StringComparison.Ordinal).Should().Be(full);
        ConversationMessageStatus.Describe(message with { Outcome = null }, ConversationActivityRoute.ThroughWorkbench).Should()
            .Be("No reply recorded yet. Open the workbench, then open Activity and choose Check work to see what's still running.");
    }

    [Fact]
    public void SmallConversationViewRewordsOnlyTheRecordedRecoverySentence()
    {
        var message = new Kora.Core.Conversation.ConversationMessage(HostRequest.Create(RequestOrigin.LocalUi),
            new(1), 1, 2, DateTimeOffset.UnixEpoch, "private original message", ModelTurnOutcome.Unknown, ModelTurnReason.InvalidProviderResponse);
        const string other = " Open Activity and choose Check work, said the tool result.";
        var shown = ConversationMessageStatus.Describe(message);
        var small = ConversationMessageStatus.Describe(message, ConversationActivityRoute.ThroughWorkbench);
        var status = "Retry: " + shown + other;

        ConversationMessageStatus.ForRoute(status, shown, small).Should().Be("Retry: " + small + other);
        ConversationMessageStatus.ForRoute("Your reply: " + shown, shown, small).Should().Be("Your reply: " + small);
        ConversationMessageStatus.ForRoute(shown + " " + shown, shown, small).Should()
            .Be(small + " " + shown, "text after the host sentence is kept even when it repeats the sentence");
        ConversationMessageStatus.ForRoute("Tool said: " + shown, shown, small).Should()
            .Be("Tool said: " + shown, "a sentence the host didn't place at the start is never reworded");
        ConversationMessageStatus.ForRoute(other, shown, small).Should().Be(other);
        ConversationMessageStatus.ForRoute(status, null, null).Should().Be(status);
        ConversationMessageStatus.ForRoute(status, shown, null).Should()
            .Be(status, "an unavailable alternate route must not remove the recorded recovery sentence");
        ConversationMessageStatus.ForRoute(status, shown, shown).Should().Be(status);
    }

    [Theory]
    [InlineData(DetailSensitivity.Public, false, true)]
    [InlineData(DetailSensitivity.Private, false, true)]
    [InlineData(DetailSensitivity.DisclosureConfirmationRequired, false, false)]
    [InlineData(DetailSensitivity.DisclosureConfirmationRequired, true, true)]
    public void Native_copy_revalidates_access_and_additional_disclosure_without_touching_clipboard(
        DetailSensitivity sensitivity, bool confirmed, bool permitted)
    {
        var item = Item(source: "exact\ttext\r\n", sensitivity: sensitivity);
        var viewer = new DetailViewerState(item);
        viewer.TryGetCopySource(true, confirmed, out var text).Should().Be(permitted);
        text.Should().Be(permitted ? item.Source : null);
        viewer.TryGetCopySource(false, true, out text).Should().BeFalse();
        text.Should().BeNull();
        viewer.Status.Should().Contain("blocked");
        viewer.Content.Should().BeSameAs(item);
    }

    [Fact]
    public void Native_selection_copy_uses_exact_current_representation_and_rejects_empty_stale_or_invalid_ranges()
    {
        var viewer = new DetailViewerState(Item(source: "a\tb\r\nc"));
        viewer.TryGetCopySelection(true, false, 1, 4, out var copied).Should().BeTrue();
        copied.Should().Be("\tb\r\n");
        viewer.CompleteRender(1, "semantic\ntext", "Rendered.", false);
        viewer.TryGetCopySelection(true, false, 0, 8, out copied).Should().BeTrue();
        copied.Should().Be("semantic");
        viewer.TryGetCopySelection(false, true, 0, 1, out copied).Should().BeFalse();
        copied.Should().BeNull();
        foreach (var (start, length) in new[] { (-1, 1), (0, 0), (0, -1), (100, 1), (0, 100), (int.MaxValue, int.MaxValue) })
        {
            viewer.TryGetCopySelection(true, false, start, length, out copied).Should().BeFalse();
            copied.Should().BeNull();
            viewer.Status.Should().Contain("nonempty range");
        }
        viewer.SetSource(true);
        viewer.TryGetCopySelection(true, false, 0, viewer.ActiveText.Length, out copied).Should().BeTrue();
        copied.Should().Be("a\tb\r\nc");
        viewer.Close();
        viewer.TryGetCopySelection(true, true, 0, 1, out copied).Should().BeFalse();
    }

    [Fact]
    public void Passive_viewing_does_not_mutate_existing_host_task_or_authorization_identity()
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var task = new HostTaskRecord(request, new(1), HostTaskState.Succeeded);
        var source = new DetailSessionSource(request.SessionId, request.RequestId, request.TaskId);
        var item = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), DetailContentKind.PlainText,
            DetailContentOrigin.FinalizedResponse, DetailSensitivity.Private, "Result", "Host finalized result", "text", source);
        var registry = new DetailViewerRegistry();
        var viewer = registry.Open(item, true);
        viewer.Search("text");
        viewer.SetSource(true);
        viewer.TryGetCopySource(true, false, out _);
        registry.Close(item.Reference);
        task.State.Should().Be(HostTaskState.Succeeded);
        task.Revision.Value.Should().Be(1);
        task.Request.Should().BeSameAs(request);
    }

    [Fact]
    public void Presentation_trace_is_truthful_and_does_not_leak_source_or_claim_session_authority()
    {
        var stopped = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => string.Equals(source.Name, "Kora.Application", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);
        var registry = new DetailViewerRegistry();
        var item = Item(source: "private body");
        var viewer = registry.Open(item, true);
        viewer.Find("private body", SnapshotFindDirection.First).Should().BeTrue();
        viewer.CancelFind(clearQuery: true);
        registry.Open(item, true);
        var blocked = () => registry.Open(item, false);
        blocked.Should().Throw<InvalidOperationException>();
        stopped.Select(activity => activity.Status).Should().Equal(
            ActivityStatusCode.Ok, ActivityStatusCode.Ok, ActivityStatusCode.Error);
        stopped.Should().OnlyContain(activity => activity.OperationName == "presentation.open");
        stopped.SelectMany(activity => activity.TagObjects).Should().NotContain(tag =>
            tag.Key == "kora.session.id" || Equals(tag.Value, "private body"));
    }

    private static AdmittedDetailContent Item(DetailContentReference? reference = null,
        string source = "source", DetailSensitivity sensitivity = DetailSensitivity.Public) =>
        new(reference ?? new(new(Guid.NewGuid()), 1), DetailContentKind.Markdown,
            DetailContentOrigin.EmbeddedDocument, sensitivity, "Guide page", "Embedded guide", source);
}
