using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>A single live recording, not an item reconstructed by listing or opening a session.</summary>
public sealed record FreshSessionNotice(HostRequest Request, HostRevision Generation, DateTimeOffset RecordedAt,
    string Text);
