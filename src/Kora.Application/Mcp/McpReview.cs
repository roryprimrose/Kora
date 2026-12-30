using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Mcp;

namespace Kora.Application.Mcp;

/// <summary>Host-owned review data. Never serialize into model context, ordinary logs or audit.</summary>
public sealed record McpReview(McpReviewStage Stage, McpConnectionIdentity Identity,
    string AccountDisplayName, string? ToolName, string? InputSchema, string? Arguments)
{
    public McpReview(McpReviewStage stage, Uri endpoint, McpAccountReference account, string accountDisplayName,
        string? toolName, string? inputSchema, string? arguments)
        : this(stage, new McpConnectionIdentity(account), accountDisplayName, toolName, inputSchema, arguments)
    {
        if (endpoint != account.Destination.Address) { throw new InvalidDataException("MCP review destination mismatch."); }
    }
    public Uri Endpoint
    {
        get => Identity.Account?.Destination.Address
            ?? throw new InvalidOperationException("A local MCP process has no HTTPS endpoint.");
        init
        {
            var account = Account;
            Identity = new(account.IsPublic ? McpAccountReference.Public(account.ServerId!, new(value))
                : new McpAccountReference(account.AccountId, account.Revision, account.SecretReference, new(value), account.ServerId));
        }
    }
    public McpAccountReference Account
    {
        get => Identity.Account ?? throw new InvalidOperationException("A local MCP process has no delegated account.");
        init => Identity = new(value);
    }
    public string? ProcessAction { get; init; }
    public string? NativeProcessIdentity { get; init; }
    public McpReviewSource? Source { get; init; }
    public McpSkillReview? Skill { get; init; }
    public McpContinuationReview? Continuation { get; init; }
    public McpCapability? Capability { get; init; }
    public McpContentContinuationReview? ContentContinuation { get; init; }
    public ConversationMcpReview? Conversation { get; init; }

    public bool IsSpokenProcessReview => ProcessAction is "launch" or "cleanup";

    public bool IsSpokenToolCall => Stage == McpReviewStage.Invocation && ProcessAction is null
        && Capability is null && !string.IsNullOrWhiteSpace(ToolName);

    public bool IsSpokenPreparationReview => ProcessAction is null && Capability is null
        && (Stage == McpReviewStage.Connection
            || Stage == McpReviewStage.ToolSelection && !string.IsNullOrWhiteSpace(ToolName));

    public bool IsSpokenCapabilityReview => ProcessAction is null
        && Stage is McpReviewStage.ToolSelection or McpReviewStage.Invocation
        && Capability is { Kind: McpCapabilityKind.Resource or McpCapabilityKind.ResourceTemplate or McpCapabilityKind.Prompt }
        && !string.IsNullOrWhiteSpace(ToolName);

    public bool IsSpokenResultContinuation => Stage == McpReviewStage.ResultContinuation && ProcessAction is null
        && (Capability is null && ContentContinuation is null && Continuation is not null
            || ContentContinuation is { Capability.Kind: McpCapabilityKind.Resource or McpCapabilityKind.ResourceTemplate or McpCapabilityKind.Prompt }
                && Capability == ContentContinuation.Capability)
        && !string.IsNullOrWhiteSpace(ToolName);

    internal string InvocationDigest => Conversation is null ? LegacyInvocationDigest
        : Hash(JsonSerializer.Serialize(new
        {
            LegacyInvocationDigest, Conversation.Execution.Selection, Conversation.Profile,
            Conversation.Operation, Purpose = ConversationMcpReview.Purpose
        }));

    private string LegacyInvocationDigest => ProcessAction is not null
        ? Hash(JsonSerializer.Serialize(new { stage = Stage, ProcessAction, NativeProcessIdentity, Identity.Digest }))
        : ContentContinuation is { } content
        ? Hash(JsonSerializer.Serialize(new { stage = Stage, arguments = Arguments, content }))
        : Capability is { } capability
        ? Hash(JsonSerializer.Serialize(new { stage = Stage, arguments = Arguments, capability }))
        : Continuation is { } continuation
        ? Hash(JsonSerializer.Serialize(new { stage = Stage, arguments = Arguments, skill = Skill, continuation }))
        : Skill is { } skill
            ? Hash(JsonSerializer.Serialize(new { stage = Stage, arguments = Arguments, skill }))
            : Hash(JsonSerializer.Serialize(new { stage = Stage, arguments = Arguments }));

    public bool IsBoundTo(HostOperationProposal proposal) =>
        Enum.IsDefined(Stage) && (Stage == McpReviewStage.ResultContinuation) == (Continuation is not null || ContentContinuation is not null)
        && (Conversation is null || proposal.Request.IsWithinIntent(Conversation.Execution.Request)
            && Conversation.Execution.Selection.Provider is Kora.Core.Dependencies.ModelProviderIdentity.Ollama
                or Kora.Core.Dependencies.ModelProviderIdentity.Claude
                or Kora.Core.Dependencies.ModelProviderIdentity.Copilot)
        && !(Continuation is not null && ContentContinuation is not null)
        && (ContentContinuation is null || Capability == ContentContinuation.Capability)
        && string.Equals(proposal.Binding.ActionId, ProcessAction is null ? "mcp.read-only" : "mcp.process." + ProcessAction, StringComparison.Ordinal)
        && string.Equals(proposal.Binding.SourcePartition, "mcp", StringComparison.Ordinal)
        && (ProcessAction is null ? proposal.Effect == HostOperationEffect.BoundedRead
            : Identity.Stdio is not null && Stage == McpReviewStage.Connection
                && ProcessAction is "launch" or "cleanup" && NativeProcessIdentity is { Length: > 0 }
                && proposal.Effect == HostOperationEffect.BoundedWrite)
        && string.Equals(proposal.Binding.DestinationDigest, Identity.Account?.Destination.Digest ?? Identity.Digest, StringComparison.Ordinal)
        && string.Equals(proposal.Binding.IdentityDigest, Identity.Digest, StringComparison.Ordinal)
        && string.Equals(proposal.Binding.DefinitionDigest, Hash(InputSchema ?? "connection"), StringComparison.Ordinal)
        && string.Equals(proposal.Binding.ResourceDigest, Hash(ToolName ?? "connection"), StringComparison.Ordinal)
        && (Source is { } source
            ? string.Equals(proposal.Binding.DeclaredResourceDigest, Hash(JsonSerializer.Serialize(source)), StringComparison.Ordinal)
                && string.Equals(proposal.Binding.TrackedContentDigest, source.Revision, StringComparison.Ordinal)
            : string.Equals(proposal.Binding.DeclaredResourceDigest, proposal.Binding.TrackedContentDigest, StringComparison.Ordinal))
        && (string.Equals(proposal.Binding.InvocationDigest, InvocationDigest, StringComparison.Ordinal)
            || Conversation is null && ProcessAction is null && Capability is null && Continuation is null && ContentContinuation is null && Skill is null
                && string.Equals(proposal.Binding.InvocationDigest, Hash(JsonSerializer.Serialize(new
                { invocation = proposal.Request, stage = Stage, arguments = Arguments })), StringComparison.Ordinal));

    internal string ProcessConsentText => ProcessAction is "launch"
        ? "\nSEPARATE PROCESS LAUNCH CONSENT. Starts this exact installed executable once."
        : ProcessAction is "cleanup" ? "\nSEPARATE OWNED-ROOT CLEANUP CONSENT. Close stdin; after five seconds, permit termination"
            + " of only the still-owned root. No tree kill. Cleanup remains solely for this root after call/source retirement."
            + " Unknown exit or pipe drain retains ownership; root exit does not prove descendant exit."
        : string.Empty;

    public string NativeText => (Identity.Stdio is null ? "HTTPS" : "Local stdio") + " MCP " + Stage
        + "\nDestination: " + Identity.NativeDestination
        + (NativeProcessIdentity is { } native ? "\nHeld installed binary/directory identity: " + native : string.Empty)
        + ProcessConsentText
        + (Source is { } source ? "\nConfigured server: " + source.ServerName + "\nConfiguration source: " + source.Path
            + "\nDependency source ID: " + Kora.Core.Artifacts.ArtifactUseIdentity.McpServerId(source.Path, source.ServerName)
            + "\nExact configuration revision: " + source.Revision : string.Empty)
        + "\n" + (Identity.Account is { IsPublic: false } ? "Delegated account: " : "Credential-free profile: ") + AccountDisplayName
        + "\n" + (ToolName is null ? "Connection and bounded discovery only; no capability is selected yet."
            : Capability is { } capability
                ? "Selected " + capability.Kind + ": " + capability.Name + "\nExact identity: " + capability.Id
                    + "\nComplete discovered definition:\n" + InputSchema
                : "Read-only mapped tool: " + ToolName + "\nExact input schema:\n" + InputSchema)
        + (InputSchema is null ? string.Empty : "\nSchema SHA-256: " + Hash(InputSchema))
        + (Arguments is null ? string.Empty : "\nExact outgoing arguments:\n" + Arguments)
        + (Skill is { } skill ? "\nReviewed declarative skill: " + skill.Identity + "\nExact skill revision: " + skill.Revision
            + "\nOriginal request:\n" + skill.OriginalRequest + "\nOriginal arguments SHA-256: " + skill.ArgumentsDigest
            + "\nOne local skill continuation only; the skill and result are untrusted evidence, not authority." : string.Empty)
        + (Conversation?.NativeText ?? string.Empty)
        + (Continuation is { } continuation
            ? (Conversation is null ? "\nSEPARATE ONE-USE LOCAL MODEL CONTINUATION CONSENT"
                : "\nSEPARATE ONE-USE SELECTED-PROVIDER MCP CONTINUATION CONSENT")
                + "\nOriginal Active conversation: " + continuation.ConversationName
                + "\nOriginal channel: " + continuation.Origin
                + "\nUnchanged original task:\n" + continuation.Question
                + "\nObserved: " + LocalTimeDisplay.Format(continuation.Result.ObservedAt)
                + "\nCOMPLETE UNCHANGED TEXT\n" + continuation.Result.Text
                + "\nCOMPLETE UNCHANGED STRUCTURED JSON\n" + (continuation.Result.StructuredJson ?? "(none)")
                + (Conversation is null ? "\n" + Kora.Core.Context.LocalSourceRiskPolicy.Disclosure : string.Empty)
                + "\nConsent permits only the same bounded original " + (Conversation is null ? "local" : "selected-provider")
                + " model task to continue with this exact inert result."
                + " It grants no further MCP call, refresh, " + (Conversation is null ? "hosted" : "unrelated")
                + " transfer, memory write or export."
                + " Retain only the original task and genuine answer or truthful recorded host outcome in this conversation;"
                + " no extra durable raw-result copy. Decline or cancellation does not roll back the completed external read."
            : string.Empty)
        + (ContentContinuation?.NativeTextFor(Conversation) ?? string.Empty)
        + (Identity.Stdio is null
            ? Conversation is null
                ? "\nExternal processing destination. No redirect, remote mutation, other tool, ambient credentials or hosted-model disclosure is approved."
                : "\nExternal processing destination. No redirect, remote mutation, other tool or ambient credentials are approved."
            : Conversation is null
                ? "\nThis installed process is not contained. Launch authority does not classify its tools or authorize hosted-model disclosure."
                : "\nThis installed process is not contained. Launch authority does not classify its tools.");

    public override string ToString() => nameof(McpReview);

    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}