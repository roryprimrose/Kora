using Kora.Core.Hosting;

namespace Kora.Core.Storage;

/// <summary>Metadata for one retained screenshot; content is read separately.</summary>
public sealed record RetainedScreenshotSummary(Guid Id, HostId<SessionIdentity> Session, HostId<RequestIdentity> Request,
    DateTimeOffset CapturedAt, int Index, string Label, int Width, int Height, string Digest);
