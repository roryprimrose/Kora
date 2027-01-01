using Avalonia.Controls;

namespace Kora.Controls;

/// <summary>Opens location management from the invoking control, optionally focused on unavailable locations.</summary>
internal sealed record ComponentCategoryLocations(bool IsFile, int UnavailableCount, Action<Button, bool> Open);
