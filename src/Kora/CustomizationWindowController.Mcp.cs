using System.Text;
using System.Text.Json;

using Kora.Core.Customizations;

namespace Kora;

internal sealed partial class CustomizationWindowController
{
    private async Task<bool> ConsentMcpRead(CustomizationSource selected, Func<bool> current,
        Action<Kora.Application.Definitions.IInstructionMutationReview.Answer?> admittedAnswer, CancellationToken token)
    {
        if (selected.Scope != CustomizationScope.Kora)
        {
            window!.Status.Text = "Personal and additional MCP files remain metadata-only here. No endpoint, launch configuration or credentials were disclosed. Add one explicit Kora HTTPS entry instead.";
            return false;
        }
        const string disclosure = "Show the HTTPS address for this entry so you can edit it. Other entries stay private and unchanged. "
            + "Kora won't open a file with extra top-level fields or an entry with unsupported or sensitive fields. "
            + "This doesn't share data with AI, turn on the server, connect, use an account, discover or run tools, or grant permission.";
        var decision = ItemDecision("Review private MCP source read", disclosure, current);
        var choice = await window!.Review("Review private MCP source read",
            selected.Name + "\n" + selected.Id + "\n" + selected.Location + "\n" + disclosure,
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
        if (file is null) { window.McpUrl.Text = string.Empty; return; }
        using var document = JsonDocument.Parse(file.Text, new JsonDocumentOptions
        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        window.McpUrl.Text = document.RootElement.GetProperty("url").GetString();
    }

    private void FlushMcpFields()
    {
        if (draft.Count != 1) { return; }
        var bytes = draft[0].CopyBytes();
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        var url = window!.McpUrl.Text ?? string.Empty;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1 || !reader.ValueTextEquals("url"u8)) { continue; }
            if (!reader.Read() || reader.TokenType != JsonTokenType.String) { break; }
            if (reader.ValueTextEquals(url)) { return; }
            // Replace only the address token, preserving JSONC comments, formatting and the optional transport field.
            var start = checked((int)reader.TokenStartIndex);
            var end = checked((int)reader.BytesConsumed);
            draft[0] = new(draft[0].Name, [.. bytes.AsSpan(0, start), .. JsonSerializer.SerializeToUtf8Bytes(url), .. bytes.AsSpan(end)]);
            return;
        }
        throw new InvalidDataException("The selected MCP entry has no editable HTTPS address.");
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
