using System.ComponentModel;
using Avalonia.Threading;
using Kora.Application.Hosting.McpResultFollowUp;
using Kora.Application.Mcp;
using Kora.Core.Authorization;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora;

internal sealed partial class SessionsViewModel
{
    private readonly McpResultCapture mcpResultCapture = new();
    private McpResultObservation? mcpObservation;
    private McpResultFollowUpWorkflow? mcpFollowUpWorkflow;
    private McpResultFollowUpReview? mcpFollowUpReview;
    private long mcpObservationSelection;
    private long mcpObservationEpoch;
    private long mcpQuestionRevision;
    private bool observingMcpFollowUp;
    private bool retiringMcpFollowUp;
    private string mcpFollowUpQuestion = string.Empty;
    private string mcpFollowUpOutcome = string.Empty;
    internal IMcpResultSourceUse McpResultSourceUse { get; set; } = Kora.Application.Context.LocalSourceUsePolicy.Instance;
    internal Task McpFollowUpRetirement { get; private set; } = Task.CompletedTask;

    private bool McpObservationCurrent => mcpObservation is { } source && !closed && access.CanInspect && access.CanControl
        && source.Control == access.ControlRevision && selected == source.Target
        && selectionEpoch == mcpObservationEpoch && mcpSelectionRevision == mcpObservationSelection
        && HasCurrentMcpOptions && ReferenceEquals(mcpResult, source.Result) && mcpResultRequest == source.Request
        && string.Equals(mcpServer?.Id, source.ServerId, StringComparison.Ordinal)
        && (source.Mapping.Identity.Account is null || mcpAccount?.Reference == source.Mapping.Identity.Account);
    public bool CanEditMcpResultFollowUp => CanCompose && McpObservationCurrent && !IsMcpActive
        && mcpFollowUpWorkflow?.IsRunning != true
        && mcpFollowUpWorkflow?.Held != true;
    public bool CanReviewMcpResultFollowUp => CanEditMcpResultFollowUp && !string.IsNullOrWhiteSpace(mcpFollowUpQuestion);
    public bool CanConfirmMcpResultFollowUp => CanReviewMcpResultFollowUp && mcpFollowUpReview?.CanConfirm == true;
    public string McpFollowUpReviewText => McpObservationCurrent ? mcpFollowUpReview?.Text ?? string.Empty : string.Empty;
    public string McpFollowUpOutcome => McpObservationCurrent ? mcpFollowUpOutcome : string.Empty;
    public string McpFollowUpQuestion
    {
        get => McpObservationCurrent ? mcpFollowUpQuestion : string.Empty;
        set
        {
            if (!CanEditMcpResultFollowUp || string.Equals(value, mcpFollowUpQuestion, StringComparison.Ordinal)) { return; }
            mcpFollowUpReview?.Dispose();
            mcpFollowUpReview = null;
            mcpFollowUpQuestion = value;
            mcpQuestionRevision++;
            mcpFollowUpOutcome = string.Empty;
            NotifyMcpFollowUp();
        }
    }

    private async Task<McpApprovalPresentation> PresentMcpAndCaptureMappingAsync(HostOperationProposal proposal,
        HostRevision generation, McpReview review, Func<bool> admitted, CancellationToken token)
    {
        return await mcpResultCapture.PresentAsync(
            mcpPresenter ?? throw new InvalidOperationException("The native MCP presenter was retired."),
            proposal, generation, review, admitted, token);
    }

    private void CaptureMcpResultFollowUp()
    {
        if (mcpResult is not { } result || mcpResultRequest is not { } request || selected is not { } target
            || mcpServer is not { } server || mcpResultCapture.Identity is not { } identity)
        { return; }
        mcpObservation = mcpResultCapture.Capture(target, request, result, mcpResultControl,
            server.Id, server.Name, identity);
        if (mcpObservation is null) { return; }
        mcpObservationSelection = mcpSelectionRevision;
        mcpObservationEpoch = selectionEpoch;
        if (!observingMcpFollowUp)
        {
            observingMcpFollowUp = true;
            PropertyChanged += ObserveMcpFollowUp;
        }
        NotifyMcpFollowUp();
    }

    private void ObserveMcpFollowUp(object? sender, PropertyChangedEventArgs args)
    {
        if (retiringMcpFollowUp) { return; }
        if (mcpObservation is not null && !McpObservationCurrent) { RetireMcpResultFollowUp(); }
        else if (args.PropertyName is nameof(McpResultText) or nameof(IsMcpActive) or nameof(CanCompose))
        { NotifyMcpFollowUp(); }
    }

    public Task ReviewMcpResultFollowUpAsync() => RunConversationAsync(async (_, live) =>
    {
        var source = mcpObservation ?? throw new InvalidOperationException("No successful currently presented MCP observation is available.");
        var revision = mcpQuestionRevision;
        bool Current() => live() && McpObservationCurrent && ReferenceEquals(mcpObservation, source) && revision == mcpQuestionRevision;
        mcpFollowUpWorkflow ??= conversation!.CreateMcpResultFollowUpWorkflow(McpResultSourceUse);
        mcpFollowUpReview = await mcpFollowUpWorkflow.ReviewAsync(source, mcpFollowUpQuestion, Current, lifetime.Token);
        mcpFollowUpOutcome = mcpFollowUpReview.Decision.Kind switch
        {
            McpResultSourceUseKind.QualifiedLocalOnly => $"Check the tool result, where it came from and your question, then confirm if you want {AssistantNameDisplay.Current.Name} to answer from it.",
            McpResultSourceUseKind.Denied => $"{AssistantNameDisplay.Current.Name} isn't allowed to answer from this tool result. Nothing was sent.",
            _ => "Answering from this tool result is unavailable because its required source-use check is not ready. Nothing was sent. No safe override is available here.",
        };
        NotifyMcpFollowUp();
        if (mcpFollowUpWorkflow.AutomaticConsent is not null && mcpFollowUpReview.CanConfirm)
        { await CompleteMcpResultFollowUpAsync(mcpFollowUpReview, live); }
    });

    public Task ConfirmMcpResultFollowUpAsync() => RunConversationAsync(async (_, live) =>
    {
        var review = mcpFollowUpReview ?? throw new InvalidOperationException("Review the complete unchanged observation and new question first.");
        await CompleteMcpResultFollowUpAsync(review, live);
    }, submission: true);

    private async Task CompleteMcpResultFollowUpAsync(McpResultFollowUpReview review, Func<bool> live)
    {
        var revision = mcpQuestionRevision;
        bool Current() => live() && McpObservationCurrent && revision == mcpQuestionRevision;
        try
        {
            var receipt = await (mcpFollowUpWorkflow ?? throw new InvalidOperationException("The observation workflow is unavailable."))
                .ConfirmAsync(review, Current, lifetime.Token);
            if (!Current()) { throw new OperationCanceledException("The exact observation's private presentation changed."); }
            PublishConversationCompletion(receipt.Message);
            mcpFollowUpOutcome = receipt.Message.AssistantResponse is { } answer ? $"{AssistantNameDisplay.Current.Name}\n" + answer.Body
                : $"{AssistantNameDisplay.Current.Name} didn't answer (" + receipt.Message.Outcome + ", " + receipt.Message.Reason + ").";
            conversationStatus = string.Empty;
        }
        catch
        {
            mcpFollowUpOutcome = $"{AssistantNameDisplay.Current.Name} isn't sure whether it answered. Check the conversation before asking again.";
            throw;
        }
        finally
        {
            review.Dispose();
            mcpFollowUpReview = null;
            NotifyMcpFollowUp();
        }
    }

    public async Task CancelMcpResultFollowUpAsync()
    {
        mcpFollowUpReview?.Dispose();
        mcpFollowUpReview = null;
        mcpFollowUpQuestion = string.Empty;
        mcpQuestionRevision++;
        mcpFollowUpOutcome = "Cancelled. If your question was already sent, it stays in the conversation.";
        NotifyMcpFollowUp();
        try
        {
            if (mcpFollowUpWorkflow is { } workflow) { await workflow.CancelAsync(); }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Failure(logger, exception.GetType().Name);
            conversationHeld |= mcpFollowUpWorkflow?.Held == true;
            mcpFollowUpOutcome = $"{AssistantNameDisplay.Current.Name} isn't sure the question was cancelled. Check the conversation before trying again.";
            NotifyMcpFollowUp();
        }
    }

    private void RetireMcpResultFollowUp()
    {
        if (retiringMcpFollowUp) { return; }
        retiringMcpFollowUp = true;
        try
        {
            mcpObservation = null;
            McpFollowUpRetirement = CancelMcpResultFollowUpAsync();
            mcpFollowUpOutcome = string.Empty;
        }
        finally { retiringMcpFollowUp = false; }
    }

    internal Task CloseMcpResultFollowUpAsync()
    {
        RetireMcpResultFollowUp();
#pragma warning disable VSTHRD003 // Return this owner's exact retained cancellation/join, not an unrelated task.
        return McpFollowUpRetirement;
#pragma warning restore VSTHRD003
    }

    private void NotifyMcpFollowUp()
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(NotifyMcpFollowUp);
            return;
        }
        foreach (var name in new[] { nameof(McpFollowUpQuestion), nameof(McpFollowUpReviewText), nameof(McpFollowUpOutcome),
            nameof(CanEditMcpResultFollowUp), nameof(CanReviewMcpResultFollowUp), nameof(CanConfirmMcpResultFollowUp) })
        { OnPropertyChanged(name); }
    }
}
