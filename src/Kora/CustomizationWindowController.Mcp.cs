using System.Text;
using System.Text.Json;

using Kora.Core.Customizations;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private static readonly JsonSerializerOptions McpEntryJson = new() { WriteIndented = true };
    private async Task<bool> ConsentMcpRead(CustomizationSource selected, Func<bool> current,
        Action<Kora.Application.Definitions.IInstructionMutationReview.Answer?> admittedAnswer, CancellationToken token)
    {
        if (selected.Scope != CustomizationScope.Kora)
        {
            window!.Status.Text = "Personal and additional MCP files remain metadata-only here. No endpoint, launch configuration or credentials were disclosed. Add one explicit Kora HTTPS entry instead.";
            return false;
        }
        var decision = ItemDecision("Review private MCP source read",
            "Read only this exact selected entry into native HTTPS fields. Other entries stay undisclosed and unchanged. "
            + "Only url and optional type http are editable. Additional root fields and unsupported or sensitive selected-entry fields fail closed. "
            + "No model disclosure, source inclusion, connection, account, discovery, tool or grant is approved.", current);
        var choice = await window!.Review("Review private MCP source read",
            selected.Name + "\n" + selected.Id + "\n" + selected.Location
            + "\nRead only this exact selected entry into native HTTPS fields. Other entries stay undisclosed and unchanged."
            + "\nOnly url and optional type http are editable. Additional root fields and unsupported or sensitive selected-entry fields fail closed."
            + "\nNo model disclosure, source inclusion, connection, account, discovery, tool or grant is approved.",
            decision, token, "Show selected HTTPS entry", "Cancel");
        RequireCurrent(current, token);
        if (choice is not "Show selected HTTPS entry")
        { window.Status.Text = "MCP source read cancelled. No endpoint was disclosed and nothing was written."; }
        admittedAnswer(decision.Answer);
        return choice is "Show selected HTTPS entry";
    }

    private void ShowMcpFields()
    {
        if (window is null || source?.Kind != CustomizationKind.McpServer) { return; }
        var file = draft.SingleOrDefault();
        if (file is null) { window.McpUrl.Text = string.Empty; window.McpHttpType.IsChecked = false; return; }
        using var document = JsonDocument.Parse(file.Text, new JsonDocumentOptions
        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        window.McpUrl.Text = document.RootElement.GetProperty("url").GetString();
        window.McpHttpType.IsChecked = document.RootElement.TryGetProperty("type", out _);
    }

    private void FlushMcpFields()
    {
        if (draft.Count != 1) { return; }
        using var document = JsonDocument.Parse(draft[0].Text, new JsonDocumentOptions
        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        var url = window!.McpUrl.Text ?? string.Empty;
        var explicitType = window.McpHttpType.IsChecked == true;
        if (string.Equals(url, document.RootElement.GetProperty("url").GetString(), StringComparison.Ordinal)
            && explicitType == document.RootElement.TryGetProperty("type", out _)) { return; }
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["url"] = url };
        if (explicitType) { values.Add("type", "http"); }
        draft = [new(source!.PrimaryFile, JsonSerializer.SerializeToUtf8Bytes(values, McpEntryJson))];
    }

    private string McpReviewText()
    {
        var result = new StringBuilder("ONE KORA-OWNED HTTPS MCP ENTRY\nName: " + source!.Name
            + "\nSource-qualified ID: " + source.Id + "\nSource and destination: " + source.Location
            + "\nNew files use a servers object. Existing servers or mcpServers JSON/JSONC retain all bytes outside the selected entry."
            + "\nSaving disables this server and separately removes it from MCP use. It does not register or include a removed customization root."
            + "\nNo authentication, account, grant, discovery, tool, model or network operation is approved."
            + "\nImmediately before replacing this same file, the host checks its complete identity, bytes, stability, security and parent directory binding."
            + "\nThe final disk comparison does not lock out external edits: a last-moment same-name change can race the replacement."
            + "\nReadback must match the saved file's identity and complete content. If the result is uncertain, the server stays excluded until fresh inspection. Undo is not confirmed.\n\n");
        var before = baseline?.Files.Single().Text;
        var after = draft.Single().Text;
        result.AppendLine("COMPLETE ORIGINAL ENTRY\n" + (before ?? "(Entry absent; unrelated entries remain unchanged)"));
        result.AppendLine("COMPLETE PROPOSED ENTRY\n" + after);
        result.AppendLine("EXACT ENTRY REPLACEMENT DIFF (all original lines removed; all proposed lines added)");
        if (before is not null) { result.AppendLine("-" + before.Replace("\n", "\n-", StringComparison.Ordinal)); }
        result.AppendLine("+" + after.Replace("\n", "\n+", StringComparison.Ordinal));
        return result.ToString();
    }

    private async Task<bool> ConfirmMcpSave(string review, Func<bool> current, CancellationToken token)
    {
        const string effect = "The server is saved disabled and independently excluded. No connection, account or tool is approved.";
        var readback = spokenReviewLifetime is null ? null : "MCP server " + source!.Name
            + ". Endpoint host: " + McpDefinitionDocument.ValidateHttpsServer(draft.Single().CopyBytes()).Address.Host
            + ". " + effect;
        var continueChoice = spokenReviewLifetime is null ? "Continue to separate Save confirmation" : "Continue to separate save confirmation";
        if (!string.Equals(await ReviewWrite("Review exact HTTPS MCP entry changes", review, source!, draft, effect,
            continueChoice, current, baseline, token, readbackOverride: readback), continueChoice, StringComparison.Ordinal)) { return false; }
        RequireCurrent(current, token);
        return await ReviewWrite("Confirm atomic MCP save",
            review + "\n\nConfirm this exact single-entry save and readback. The server stays disabled and separately excluded from MCP use."
            + "\nCancel writes neither configuration nor use controls. No source-root registration, account use or runtime activation is included.",
            source!, draft, effect, "Save disabled and excluded", current, baseline, token, readbackOverride: readback)
            is "Save disabled and excluded" && current();
    }
}
