using System.Text.Json;

using Kora.Application.Mcp;
using Kora.Application.Scripts;
using Kora.Application.Context;
using Kora.Core.Authorization;
using Kora.Core.Interaction;
using Kora.Core.Network;
using Kora.Core.Skills;

namespace Kora.Application.Interaction;

/// <summary>Exact host-owned presentation data, never model context, diagnostics or audit content.</summary>
public sealed class SpokenApprovalReadback
{
    private readonly HostQuestionRecord expectedQuestion;
    private readonly string? scriptDigest;
    private readonly bool allowScriptAlways;

    private SpokenApprovalReadback(HostQuestionRecord question, string text, string? scriptDigest = null, bool allowScriptAlways = false)
    {
        expectedQuestion = question;
        Text = text;
        this.scriptDigest = scriptDigest;
        this.allowScriptAlways = allowScriptAlways;
    }

    public string Text { get; }

    public bool Matches(HostQuestionRecord current) => HostAuthorizationService.MatchesReplyTarget(expectedQuestion, current);

    public static SpokenApprovalReadback ForPolicyExplanation(HostQuestionRecord question, PendingOperationExplanation explanation)
    {
        if (!HostAuthorizationService.SupportsSpokenReply(question) || question.Spec.SourceId is not "clipboard-read"
            || explanation.Question != question.Key || explanation.SessionGeneration != question.SessionGeneration
            || explanation.QuestionExpiresAt != question.ExpiresAt || explanation.Proposal != question.Proposal
            || explanation.Proposal.Binding != ClipboardPermissionSourceUsePolicy.CreateReadBinding())
        { throw new InvalidOperationException("The policy explanation is not bound to the exact clipboard approval card."); }
        var grant = explanation.ApplicableGrant is { } exact
            ? "A matching exact " + exact.Scope + " grant was observed. It has not been reserved or consumed."
            : "No applicable exact grant was observed. This read still needs Once, This session or Always approval.";
        return new(question, "Explanation only. The built-in clipboard read shows plain text in a temporary native preview. "
            + "Session permission level: " + explanation.SessionPolicy.DisplayName + ". " + grant
            + " Exact clipboard-read permission is required independently of the session level. "
            + "No clipboard content has been read. This explanation gives no permission to run the action or use the content in a model, speech or history.");
    }

    public bool MatchesScript(HostQuestionRecord current, ScriptPermissionReview review) =>
        Matches(current) && current.Proposal == review.Proposal
        && string.Equals(current.Spec.SourceId, review.SourceId, StringComparison.Ordinal)
        && scriptDigest is not null && string.Equals(scriptDigest, review.ScriptDigest, StringComparison.Ordinal);

    public static SpokenApprovalReadback ForScript(HostQuestionRecord question, ScriptPermissionReview review,
        bool allowSpokenAlways = false)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(review);
        if (!HostAuthorizationService.SupportsSpokenReply(question) || question.Proposal != review.Proposal || review.ScriptDigest is null)
        { throw new InvalidOperationException("The spoken script interpretation is not bound to the exact script permission card."); }
        return new(question, review.SpokenInterpretation, review.ScriptDigest, allowSpokenAlways);
    }

    public static string ReplyWindowText(HostQuestionRecord question, SpokenApprovalReadback? readback)
    {
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || (readback is not null ? !readback.Matches(question) : IsRequired(question)))
        { throw new InvalidOperationException("The automatic approval readback is not bound to the exact eligible card."); }
        var choices = question.Spec.Options.Where(option => question.Spec.SourceId is not ("script-review" or "script-access")
            || option.Id is not "never" && (option.Id is not "perpetual" || readback!.allowScriptAlways)).Select(option => option.Id switch
        {
            "once" => "approve once",
            "session" => "approve for session",
            "perpetual" => "approve always",
            _ => throw new InvalidOperationException("The approval card offers an unsupported spoken decision."),
        });
        return (readback?.Text ?? question.Spec.Text + " Operation: " + question.Proposal!.Binding.ActionId + ".")
            + " Say " + string.Join(", ", choices.Append("deny")) + ". One reply only."
            + (question.Spec.SourceId is "script-review" or "script-access"
                ? " Never remains available on screen. Deny stops this run without saving Never." : string.Empty);
    }

    public static SpokenApprovalReadback ForBundledScript(HostQuestionRecord question, BundledFixedScript script)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(script);
        if (!HostAuthorizationService.SupportsSpokenReply(question) || question.Spec.SourceId is not "bundled-fixed-script"
            || Skills.BundledActionBinding.Create(script, question.Proposal!.Binding.ImplementationDigest,
                question.Proposal.Binding.IdentityDigest) != question.Proposal.Binding)
        { throw new InvalidOperationException("The spoken bundled package readback is not bound to the exact approval card."); }
        var package = script.Package;
        return new(question, question.Spec.Text + "\nPackage: " + package.Manifest.Name
            + "\nPackage identity: " + package.Manifest.Id + " version " + package.Manifest.Version
            + "\nFixed action: " + script.Action + " (" + package.Manifest.Action + ")"
            + "\nEntry: " + package.Manifest.EntryPoint
            + "\nHelper load order: " + string.Join(", ", package.Manifest.HelperLoadOrder)
            + "\nManifest and declared file identities:\n"
            + string.Join("\n", package.Files.Select(file => file.Name + " [" + file.ResourceId + "] SHA-256: " + file.Digest))
            + "\nContained runtime SHA-256: " + question.Proposal.Binding.ImplementationDigest
            + "\nInteractive identity SHA-256: " + question.Proposal.Binding.IdentityDigest);
    }

    public static SpokenApprovalReadback ForWebPage(HostQuestionRecord question, Uri address)
    {
        if (!HostAuthorizationService.SupportsSpokenReply(question) || question.Spec.SourceId is not "local-web-page"
            || !WebPageAccessBinding.Matches(question.Proposal!, address))
        { throw new InvalidOperationException("The spoken page readback is not bound to the exact approval card."); }
        return new(question, question.Spec.Text + "\nExact URL: " + address.AbsoluteUri + "\nHost: " + address.IdnHost);
    }

    public static SpokenApprovalReadback? ForMcpToolCall(HostQuestionRecord question, McpReview review)
    {
        if (!review.IsSpokenToolCall && !review.IsSpokenPreparationReview)
        { return null; }
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || !string.Equals(question.Spec.SourceId, review.Identity.Stdio is null ? "mcp-https-read-only" : "mcp-stdio-read-only",
                StringComparison.Ordinal)
            || !review.IsBoundTo(question.Proposal!))
        { throw new InvalidOperationException("The spoken MCP readback is not bound to the exact approval card."); }
        return new(question, question.Spec.Text + "\nServer: " + (review.Source?.ServerName ?? review.Identity.NativeDestination)
            + "\nDestination: " + review.Identity.NativeDestination
            + (review.IsSpokenPreparationReview
                ? "\nAccount or local profile: " + review.AccountDisplayName
                    + (review.Stage == McpReviewStage.Connection
                        ? "\nConnection and bounded discovery only; no tool invocation is approved."
                        : "\nTool: " + review.ToolName + "\nSchema SHA-256: " + question.Proposal!.Binding.DefinitionDigest
                            + "\nTool selection only; no tool invocation is approved.")
                : "\nTool: " + review.ToolName)
            + (review.Conversation is { } conversation ? "\nResult-use provider: " + conversation.Execution.Selection.Provider : string.Empty)
            + (review.Skill is { } skill ? "\nSkill: " + skill.Identity : string.Empty));
    }

    public static SpokenApprovalReadback? ForMcpProcess(HostQuestionRecord question, McpReview review)
    {
        if (!review.IsSpokenProcessReview) { return null; }
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || !string.Equals(question.Spec.SourceId, "mcp-process-" + review.ProcessAction, StringComparison.Ordinal)
            || !review.IsBoundTo(question.Proposal!))
        { throw new InvalidOperationException("The spoken MCP process readback is not bound to the exact approval card."); }
        var profile = review.Identity.Stdio!;
        return new(question, question.Spec.Text
            + "\nServer: " + (review.Source?.ServerName ?? "local stdio server")
            + "\nProcess action: " + review.ProcessAction
            + "\nExecutable: " + profile.Executable
            + "\nHeld installed binary/directory identity: " + review.NativeProcessIdentity
            + "\nWorking directory: " + profile.WorkingDirectory
            + "\nLiteral argument count (values shown on screen): " + profile.Arguments.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
            + "\nEnvironment values are shown on screen only."
            + review.ProcessConsentText
            + "\nThis installed process is not contained. Launch authority does not classify its tools or authorize hosted-model disclosure.");
    }

    public static SpokenApprovalReadback? ForResultContinuation(HostQuestionRecord question, McpReview review)
    {
        if (!review.IsSpokenResultContinuation) { return null; }
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || !string.Equals(question.Spec.SourceId, review.Conversation is null
                ? "mcp-local-result-continuation" : "mcp-selected-provider-result-continuation", StringComparison.Ordinal)
            || !review.IsBoundTo(question.Proposal!))
        { throw new InvalidOperationException("The spoken MCP result is not bound to the exact continuation card."); }
        var shape = review.ContentContinuation is { } content
            ? "\nCapability: " + content.Capability.Kind + " " + content.Capability.Name
                + "\nResult size: " + CountText(content.Document.Blocks.Sum(block => block.Text.Length),
                    content.Document.Blocks.Sum(block => CountLines(block.Text)))
                + "\nText blocks: " + Count(content.Document.Blocks.Length)
                + ". Resource identities: " + Count(content.Document.Blocks.Count(block => block.Uri is not null))
                + ". Template roles: " + Count(content.Document.Blocks.Count(block => block.Role is not null)) + "."
            : "\nTool: " + review.ToolName
                + "\nResult size: " + CountText(review.Continuation!.Result.Text.Length, CountLines(review.Continuation.Result.Text))
                + (review.Continuation.Result.StructuredJson is { } json
                    ? "\nStructured data: 1 result, " + CountText(json.Length, CountLines(json)) + "."
                    : "\nStructured data: 0 results.");
        return new(question, question.Spec.Text + "\nServer: " + (review.Source?.ServerName
                ?? (review.Identity.Stdio is null ? "HTTPS server" : "local stdio server"))
            + shape
            + (review.Conversation is { } conversation
                ? "\nResult-use provider: " + conversation.Execution.Selection.Provider
                    + ". Destination: continue with that selected provider."
                : "\nDestination: continue locally.")
            + "\nOnce only. The complete result is shown on screen and will not be spoken.");
    }

    private static string Count(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string CountText(int characters, int lines) =>
        Count(characters) + (characters == 1 ? " character, " : " characters, ") + Count(lines) + (lines == 1 ? " line" : " lines");

    private static int CountLines(string text)
    {
        if (text.Length == 0) { return 0; }
        var count = 0;
        foreach (var line in text.AsSpan().EnumerateLines()) { count++; }
        return count;
    }

    public static SpokenApprovalReadback? ForMcpCapability(HostQuestionRecord question, McpReview review)
    {
        if (!review.IsSpokenCapabilityReview) { return null; }
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || !string.Equals(question.Spec.SourceId, review.Identity.Stdio is null ? "mcp-https-read-only" : "mcp-stdio-read-only",
                StringComparison.Ordinal)
            || !review.IsBoundTo(question.Proposal!))
        { throw new InvalidOperationException("The spoken MCP capability is not bound to the exact approval card."); }
        var capability = review.Capability!;
        return new(question, question.Spec.Text + "\nServer: " + (review.Source?.ServerName ?? review.Identity.NativeDestination)
            + "\nDestination: " + review.Identity.NativeDestination
            + "\nCapability: " + capability.Kind + " " + capability.Name
            + (review.Stage == McpReviewStage.ToolSelection
                ? "\nCapability selection only; no invocation is approved."
                : "\nArgument names (values shown on screen): " + CapabilityArgumentNames(review))
            + (review.Conversation is { } conversation ? "\nResult-use provider: " + conversation.Execution.Selection.Provider : string.Empty));
    }

    private static string CapabilityArgumentNames(McpReview review)
    {
        if (review.Capability!.Kind == Kora.Core.Mcp.McpCapabilityKind.Resource) { return "(none)"; }
        using var outgoing = JsonDocument.Parse(review.Arguments!);
        using var template = review.Capability.Kind == Kora.Core.Mcp.McpCapabilityKind.ResourceTemplate
            ? JsonDocument.Parse(outgoing.RootElement.GetProperty("Parameters").GetString()!)
            : null;
        var parameters = template?.RootElement ?? outgoing.RootElement;
        return string.Join(", ", parameters.EnumerateObject().Select(property => property.Name));
    }

    public static SpokenApprovalReadback ForScreenTool(HostQuestionRecord question)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (!HostAuthorizationService.SupportsSpokenReply(question)
            || !Screen.ScreenToolPermissionPolicy.TryDescribe(question.Proposal!.Binding, out var toolId, out var destination))
        { throw new InvalidOperationException("The spoken screen tool readback is not bound to the exact approval card."); }
        return new(question, question.Spec.Text + "\nTool: " + toolId + "\nDestination: " + destination);
    }

    /// <summary>Cards whose spoken approval must first read back their exact destination.</summary>
    public static bool IsRequired(HostQuestionRecord question)
    {
        ArgumentNullException.ThrowIfNull(question);
        return question.Spec.SourceId is "bundled-fixed-script" or "local-web-page" or "mcp-https-read-only" or "mcp-stdio-read-only"
            or "script-review" or "script-access"
            or "mcp-local-result-continuation" or "mcp-selected-provider-result-continuation"
            or "mcp-process-launch" or "mcp-process-cleanup"
            || question.Proposal is { } proposal && Screen.ScreenToolPermissionPolicy.IsQuestionSource(question.Spec.SourceId, proposal);
    }

    public override string ToString() => nameof(SpokenApprovalReadback);
}
