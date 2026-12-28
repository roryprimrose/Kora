namespace Kora;

internal sealed record SessionRowState(SessionRowKind Kind, string Reason, bool HasUnseenOutput, string AccessibleName);
