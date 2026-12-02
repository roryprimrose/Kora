using Kora.Application.Infrastructure;

namespace Kora.Application.ViewModels;

// One custom content source in Settings, with the actions shown on its row.
public sealed record ArtifactSourceRow(
    string Path,
    bool IsEditing,
    AsyncCommand EditCommand,
    AsyncCommand RemoveCommand,
    AsyncCommand SaveCommand,
    AsyncCommand CancelCommand);
