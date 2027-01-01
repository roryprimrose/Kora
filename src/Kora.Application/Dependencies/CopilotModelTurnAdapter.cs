using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Providers;
using Kora.Core.Tools;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Dependencies;

internal sealed class CopilotModelTurnAdapter(ICopilotTurnRuntime runtime, HostedTransmissionReviewService reviews,
    TimeProvider time, ILogger<BoundedModelTurnAdapter> logger)
    : IModelTurnAdapter, IModelAnswerTurnAdapter, IModelQuestionTurnAdapter
{
    private CopilotTurnAuthorization? authorization;
    private Func<CancellationToken, ValueTask<bool>>? current;
    public bool IsQuiescent => runtime.IsQuiescent;

    internal bool Owns(CopilotTurnAuthorization issued) => reviews.Current(issued);

    internal CopilotModelTurnAdapter Bind(CopilotTurnAuthorization issued, Func<CancellationToken, ValueTask<bool>> remainsCurrent) =>
        new(runtime, reviews, time, logger) { authorization = issued, current = remainsCurrent };

    public Task<ModelProviderReply> RunAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
        ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
        CancellationToken cancellationToken) =>
        RunCoreAsync(provenance, profile, context, invokeTool, null, cancellationToken);

    public Task<ModelProviderReply> RunWithAnswerAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
        ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
        Func<CancellationToken, ValueTask<ModelTurnReason>> validateContinuation,
        Func<ModelAnswerUpdate, CancellationToken, ValueTask> publish, CancellationToken cancellationToken) =>
        RunCoreAsync(provenance, profile, context, invokeTool, async (update, token) =>
        {
            update.Validate();
            if (update.Provenance != provenance
                || await validateContinuation(token).ConfigureAwait(false) != ModelTurnReason.None)
            { throw new InvalidDataException("Copilot provisional host admission changed."); }
            await publish(update, token).ConfigureAwait(false);
        }, cancellationToken);

    public Task<ModelProviderReply> RunWithQuestionAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
        ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
        Func<CancellationToken, ValueTask<ModelTurnReason>> validateContinuation,
        Func<ModelClarificationQuestion, CancellationToken, Task<ModelQuestionAnswerMessage>> ask,
        CancellationToken cancellationToken) =>
        RunCoreAsync(provenance, profile, context, invokeTool, null, cancellationToken, async (question, token) =>
        {
            if (await validateContinuation(token).ConfigureAwait(false) != ModelTurnReason.None)
            { throw new InvalidOperationException("Copilot question admission changed."); }
            var answer = await ask(question, token).ConfigureAwait(false);
            if (await validateContinuation(token).ConfigureAwait(false) != ModelTurnReason.None)
            { throw new InvalidOperationException("Copilot answer admission changed."); }
            return answer;
        }, validateContinuation);

    private async Task<ModelProviderReply> RunCoreAsync(ModelTurnProvenance provenance, ProviderProfileTuple? profile,
        ReadOnlyMemory<byte> context, Func<string, string, CancellationToken, ValueTask<CapabilityReply>> invokeTool,
        Func<ModelAnswerUpdate, CancellationToken, ValueTask>? publish, CancellationToken cancellationToken,
        Func<ModelClarificationQuestion, CancellationToken, Task<ModelQuestionAnswerMessage>>? ask = null,
        Func<CancellationToken, ValueTask<ModelTurnReason>>? validateContinuation = null)
    {
        async ValueTask<bool> CheckAsync(ModelDispatchStage stage, Func<CancellationToken, ValueTask<bool>> check,
            CancellationToken token)
        {
            using var timing = ModelDispatchTiming.Begin(stage, token, time);
            var valid = await check(token).ConfigureAwait(false);
            if (valid) { timing?.Complete(); }
            return valid;
        }

        async ValueTask<bool> IsCurrent(CancellationToken token) =>
            authorization is not null && current is not null && reviews.Current(authorization)
            && await reviews.PermissionCurrentAsync(authorization, token).ConfigureAwait(false)
            && await CheckAsync(ModelDispatchStage.CopilotHostPolicy, current, token).ConfigureAwait(false)
            && (authorization.SourceCurrent is null
                || await CheckAsync(ModelDispatchStage.CopilotSource, authorization.SourceCurrent, token).ConfigureAwait(false))
            && reviews.Current(authorization) && await CheckAsync(ModelDispatchStage.CopilotHostPolicy, current, token).ConfigureAwait(false);
        if (authorization is null || current is null || profile != authorization.Profile
            || !ReferenceEquals(provenance.Request, authorization.Context.Request)
            || !context.Span.SequenceEqual(authorization.Context.Serialize()) || !reviews.Current(authorization)
            || !await IsCurrent(cancellationToken).ConfigureAwait(false))
        { return new(ModelTurnOutcome.DeniedEgress, provenance.Selection); }
        if (authorization.Selection is not null && runtime is not ICopilotCustomizationTurnRuntime)
        { return new(ModelTurnOutcome.Unavailable, provenance.Selection, Reason: ModelTurnReason.UnregisteredModel); }
        if (authorization.Context.ToolMode == ModelToolMode.InteractiveConversation)
        {
            if (publish is not null || !Kora.Core.Conversation.HostedConversationHistoryContext.Supports(authorization.Context))
            { return new(ModelTurnOutcome.Denied, provenance.Selection, Reason: ModelTurnReason.ToolUseNotPermitted); }
            if (runtime is not ICopilotToolTurnRuntime tools)
            { return new(ModelTurnOutcome.Unavailable, provenance.Selection, Reason: ModelTurnReason.UnregisteredModel); }
            ValueTask<bool> Admit(CopilotTransmission transmission, CancellationToken token) =>
                ReferenceEquals(transmission.Provenance, provenance) && transmission.Profile == profile
                    ? reviews.ReviewAsync(authorization, transmission, IsCurrent, token) : ValueTask.FromResult(false);
            var transport = await tools.OpenToolTurnAsync(provenance, profile, authorization.Context,
                Admit, IsCurrent, cancellationToken).ConfigureAwait(false);
            if (transport is null)
            { return new(ModelTurnOutcome.Unavailable, provenance.Selection, Reason: ModelTurnReason.CopilotSessionUnavailable); }
            ModelProviderReply result;
            await using (var loop = new BoundedModelTurnAdapter(transport, time, logger))
            {
                async ValueTask<ModelTurnReason> Validate(CancellationToken token) =>
                    !await IsCurrent(token).ConfigureAwait(false) ? ModelTurnReason.EgressNotAdmitted
                        : validateContinuation is not null ? await validateContinuation(token).ConfigureAwait(false)
                        : ModelTurnReason.None;
                result = ask is null
                    ? await loop.RunAsync(provenance, profile, context, invokeTool, Validate, cancellationToken).ConfigureAwait(false)
                    : await loop.RunWithQuestionAsync(provenance, profile, context, invokeTool, Validate, ask, cancellationToken).ConfigureAwait(false);
            }
            if (result.Outcome == ModelTurnOutcome.Succeeded)
            {
                if (!await IsCurrent(cancellationToken).ConfigureAwait(false))
                { return new(ModelTurnOutcome.DeniedEgress, provenance.Selection) { TokenUsage = result.TokenUsage }; }
                if (validateContinuation is not null
                    && await validateContinuation(cancellationToken).ConfigureAwait(false) is { } reason
                    && reason != ModelTurnReason.None)
                { return new(ModelTurnOutcome.Denied, provenance.Selection, Reason: reason) { TokenUsage = result.TokenUsage }; }
            }
            return result;
        }
        if (ask is not null)
        { return new(ModelTurnOutcome.Denied, provenance.Selection, Reason: ModelTurnReason.ToolUseNotPermitted); }
        async ValueTask<CapabilityReply> Invoke(string id, string input, CancellationToken token)
        {
            if (!await IsCurrent(token).ConfigureAwait(false))
            { return new(CapabilityOutcome.Denied, "copilot-turn-not-current"); }
            var response = await invokeTool(id, input, token).ConfigureAwait(false);
            return await IsCurrent(token).ConfigureAwait(false) ? response : new(CapabilityOutcome.Denied, "copilot-turn-changed");
        }
        ValueTask<bool> Review(CopilotTransmission transmission, CancellationToken token) =>
            ReferenceEquals(transmission.Provenance, provenance) && transmission.Profile == profile
                ? reviews.ReviewAsync(authorization, transmission, IsCurrent, token) : ValueTask.FromResult(false);
        CopilotTurnReply reply;
        if (authorization.Selection is { } selected && runtime is ICopilotCustomizationTurnRuntime native)
        {
            reply = await native.RunSelectedAsync(provenance, profile, context, selected, IsCurrent, Review,
                cancellationToken).ConfigureAwait(false);
        }
        else if (publish is not null && runtime is ICopilotAnswerTurnRuntime streaming)
        {
            if (authorization.Context.ToolMode is not (ModelToolMode.None or ModelToolMode.InteractiveConversation))
            { return new(ModelTurnOutcome.Denied, provenance.Selection, Reason: ModelTurnReason.ToolUseNotPermitted); }
            using var vision = ModelTurnVision.Register(provenance, runtime as IModelVisionCapability);
            reply = await streaming.RunWithAnswerAsync(provenance, profile, context, IsCurrent, Invoke, Review, async (update, token) =>
            {
                if (!await IsCurrent(token).ConfigureAwait(false))
                { throw new InvalidDataException("Copilot provisional account/source authority changed."); }
                await publish(update, token).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            using var vision = ModelTurnVision.Register(provenance, runtime as IModelVisionCapability);
            reply = await runtime.RunAsync(provenance, profile, context, IsCurrent, Invoke, Review, cancellationToken).ConfigureAwait(false);
        }
        if (reply.Outcome == ModelTurnOutcome.Succeeded
            && !await IsCurrent(cancellationToken).ConfigureAwait(false))
        { return new(ModelTurnOutcome.DeniedEgress, provenance.Selection) { TokenUsage = reply.TokenUsage }; }
        return new(reply.Outcome, provenance.Selection,
            reply.Outcome == ModelTurnOutcome.Succeeded ? new LocalModelResponse(reply.Answer, null) : null, reply.Reason)
        { TokenUsage = reply.TokenUsage };
    }
}
