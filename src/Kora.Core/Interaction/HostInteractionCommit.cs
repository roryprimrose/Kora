using System.Text.Json.Serialization;

using Kora.Core.Auditing;
using Kora.Core.Scripts;

namespace Kora.Core.Interaction;

public sealed record HostInteractionCommit(
    HostInteractionSnapshot Snapshot,
    HostInteractionDecision Decision,
    SecurityAuditEvent Audit)
{
    [JsonIgnore]
    public SavedScriptInspection? SavedScript { get; init; }
}
