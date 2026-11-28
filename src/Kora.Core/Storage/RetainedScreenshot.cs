using System.Collections.Immutable;

namespace Kora.Core.Storage;

/// <summary>One retained screenshot with its exact PNG bytes; the digest is revalidated on read.</summary>
public sealed record RetainedScreenshot(RetainedScreenshotSummary Summary, ImmutableArray<byte> Png);
