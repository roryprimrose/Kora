using Kora.Application.Infrastructure;

namespace Kora.Application.ViewModels;

// One configured content location, with the actions shown on its row.
public sealed record ArtifactSourceRow(
    string Path,
    AsyncCommand EditCommand,
    AsyncCommand RemoveCommand);
