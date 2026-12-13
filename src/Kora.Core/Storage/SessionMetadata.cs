using Kora.Core.Hosting;
using System.Text.Json.Serialization;

namespace Kora.Core.Storage;

public sealed record SessionMetadata(HostId<SessionIdentity> SessionId, HostRevision Revision, SessionName Name)
{
    // The authoritative store projects this from the current metadata audit binding, not the name's text.
    [JsonIgnore]
    public SessionNameSource NameSource { get; init; }
}
