using Kora.Core.Hosting;
using System.Text.Json.Serialization;

namespace Kora.Core.Storage;

public sealed record SessionMetadata(HostId<SessionIdentity> SessionId, HostRevision Revision, SessionName Name)
{
    // The store owns naming eligibility separately from the serialized name and its historical digest.
    [JsonIgnore]
    public SessionNameSource NameSource { get; init; }
}
