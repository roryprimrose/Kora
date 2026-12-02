using Kora.Application.Infrastructure;

namespace Kora.Application.ViewModels;

// One skill, instruction, agent, prompt or MCP server, with the switch that turns it on or off.
public sealed record CustomContentItem(
    string Name,
    string Location,
    bool IsEnabled,
    string? UnavailableReason,
    AsyncCommand EnableCommand,
    AsyncCommand DisableCommand)
{
    public bool CanChange => UnavailableReason is null;
}
