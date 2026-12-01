using System.Text.Json;

using Kora.Core.Hosting;

namespace Kora.Core.Tools;

/// <summary>Untrusted metadata selector; host resolution and original-user intent remain mandatory.</summary>
public sealed class SessionMetadataSubject
{
    // A supplementary scalar can require two six-byte JSON escapes, plus the closed name object's framing.
    public const int MaximumInputUtf8Bytes = SessionName.MaximumScalars * 12 + 11;

    private SessionMetadataSubject(HostId<SessionIdentity>? id, SessionName? name)
    {
        Id = id;
        Name = name;
    }

    public HostId<SessionIdentity>? Id { get; }
    public SessionName? Name { get; }
    public bool IsCurrent => Id is null && Name is null;

    internal static SessionMetadataSubject Read(JsonElement root)
    {
        var fields = root.EnumerateObject().ToArray();
        if (fields.Length == 0) { return new(null, null); }
        if (fields.Length != 1 || fields[0].Value.ValueKind != JsonValueKind.String)
        { throw new InvalidDataException("Metadata requires the current conversation or one exact identifier/name."); }
        var value = fields[0].Value.GetString()!;
        return fields[0].Name switch
        {
            "id" when SessionMetadataSnapshot.IsCanonicalId(value) => new(new(Guid.Parse(value)), null),
            "name" => new(null, new(value)),
            _ => throw new InvalidDataException("Metadata requires one canonical identifier or complete readable name."),
        };
    }
}
