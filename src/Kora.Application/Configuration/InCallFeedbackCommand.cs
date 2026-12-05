using System.Text;

using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Configuration;

namespace Kora.Application.Configuration;

public sealed record InCallFeedbackCommand(AppearanceCommandOperation Operation, InCallFeedbackMode? Value = null, string? Error = null,
    string? SettingId = null, bool? Enabled = null, InCallFeedbackCommand.CallSettingOperation? SettingOperation = null)
{
    public const string OptionId = "calls.feedback-mode";
    public const string SpokenApprovalsId = "calls.spoken-approvals";
    public const string SpokenAlwaysApprovalsId = "calls.spoken-always-approvals";
    public const string VoiceActivationId = "calls.voice-activation";
    public const string SpeechOnceId = "calls.speech-once";
    public static IReadOnlyList<string> ReviewedSettingIds { get; } =
        [SpokenApprovalsId, SpokenAlwaysApprovalsId, VoiceActivationId, SpeechOnceId];
    public const string Syntax = "list call feedback settings | get calls.feedback-mode | status calls.feedback-mode | "
        + "set calls.feedback-mode to Voice|UI|Both|Inherit | reset calls.feedback-mode | "
        + "get|confirm|cancel calls.spoken-approvals|calls.spoken-always-approvals|calls.voice-activation|calls.speech-once | "
        + "set calls.spoken-approvals|calls.spoken-always-approvals|calls.voice-activation to On|Off | set calls.speech-once to On";
    public static IReadOnlyList<string> FixedPhrases { get; } =
        new[] { "list call feedback settings", "get " + OptionId, "status " + OptionId, "reset " + OptionId,
            "set " + OptionId + " to Voice", "set " + OptionId + " to UI",
            "set " + OptionId + " to Both", "set " + OptionId + " to Inherit" }
        .Concat(ReviewedSettingIds.SelectMany(id => new[] { "get " + id, "confirm " + id, "cancel " + id,
            "set " + id + " to On" }.Concat(id is SpeechOnceId ? [] : new[] { "set " + id + " to Off" }))).ToArray();

    public static InCallFeedbackCommand? Parse(string input, string assistantName)
    {
        var text = input.Trim();
        var name = AssistantNameRules.ResolveActivationName(text, assistantName);
        if (text.StartsWith(name, StringComparison.OrdinalIgnoreCase) && text.Length > name.Length
            && (char.IsWhiteSpace(text[name.Length]) || text[name.Length] == ','))
        {
            text = text[name.Length..].TrimStart(' ', ',', '\t');
        }
        if (!text.StartsWith("list call feedback", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("get calls.", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("status calls.feedback", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("set calls.", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("confirm calls.", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("cancel calls.", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("reset calls.feedback", StringComparison.OrdinalIgnoreCase)) { return null; }
        if (Encoding.UTF8.GetByteCount(input) > SessionCommand.MaximumInputBytes || input.Any(char.IsControl))
        {
            return new(AppearanceCommandOperation.Clarify, Error: "Call feedback input exceeds 1024 UTF-8 bytes or contains controls. " + Syntax);
        }
        foreach (var id in ReviewedSettingIds)
        {
            foreach (var operation in Enum.GetValues<CallSettingOperation>())
            {
                if (operation != CallSettingOperation.Set
                    && text.Equals(operation.ToString() + " " + id, StringComparison.OrdinalIgnoreCase))
                { return new(AppearanceCommandOperation.Get, SettingId: id, SettingOperation: operation); }
            }
            if (text.Equals("set " + id + " to On", StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Set, SettingId: id, Enabled: true, SettingOperation: CallSettingOperation.Set); }
            if (id is not SpeechOnceId && text.Equals("set " + id + " to Off", StringComparison.OrdinalIgnoreCase))
            { return new(AppearanceCommandOperation.Set, SettingId: id, Enabled: false, SettingOperation: CallSettingOperation.Set); }
        }
        if (text.Equals("list call feedback settings", StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.List); }
        if (text.Equals("get " + OptionId, StringComparison.OrdinalIgnoreCase)
            || text.Equals("status " + OptionId, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Get); }
        if (text.Equals("reset " + OptionId, StringComparison.OrdinalIgnoreCase)) { return new(AppearanceCommandOperation.Reset); }
        var prefix = "set " + OptionId + " to ";
        if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            foreach (var mode in Enum.GetValues<InCallFeedbackMode>())
            {
                if (text[prefix.Length..].Equals(mode.ToString(), StringComparison.OrdinalIgnoreCase))
                {
                    return new(AppearanceCommandOperation.Set, mode);
                }

            }
        }
        return new(AppearanceCommandOperation.Clarify, Error: Syntax);
    }
    /// <summary>Operations on one exact reviewed call protection setting.</summary>
    public enum CallSettingOperation
    {
        /// <summary>Read the current value.</summary>
        Get,
        /// <summary>Review a proposed value without saving.</summary>
        Set,
        /// <summary>Confirm one separately read-back proposal.</summary>
        Confirm,
        /// <summary>Cancel the exact pending proposal.</summary>
        Cancel,
    }
}