namespace Kora.Core.Tools;

public sealed record ScreenCaptureObservation(string Target, IReadOnlyList<ScreenCaptureItem> Images);
