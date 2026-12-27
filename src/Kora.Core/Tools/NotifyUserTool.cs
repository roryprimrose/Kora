namespace Kora.Core.Tools;

public static class NotifyUserTool
{
    public const string Id = "notify_user";
    public const int MaximumLength = 500;
    public const string Recorded = "notice-recorded-not-acknowledged";
    public const string Policy = "Call notify_user once with {\"message\":\"short notice\"} to leave a notification "
        + "in this conversation without waiting. Recording does not mean it was heard. Do not repeat it in your answer. "
        + "For input use ask_user instead. Neither tool grants approval.";

    public static CapabilityDescriptor Descriptor { get; } = new(Id, 1, CapabilityInputShape.Notification,
        CapabilityOutputShape.Descriptor, CapabilityEffect.NativePresentation, CapabilityAvailability.Available,
        Array.AsReadOnly<CapabilityLane>([CapabilityLane.Execution]), new(4096, 1, 4096));

    public static bool IsValid(string? message) => !string.IsNullOrWhiteSpace(message)
        && message.Length <= MaximumLength && !message.Any(char.IsControl)
        && string.Equals(message, message.Trim(), StringComparison.Ordinal);
}
