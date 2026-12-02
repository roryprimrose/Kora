using Kora.Core.Customizations;

namespace Kora.Application.Definitions;

// What the Settings content list needs: every discovered item with its location, and its on/off state.
public interface ICustomContentControl
{
    event EventHandler? Changed;
    Task<IReadOnlyList<CustomizationSource>> List(Func<bool> eligible, CancellationToken token);
    bool IsDisabled(CustomizationSource source);
    Task SetDisabled(CustomizationSource source, bool disabled, Func<bool> eligible, CancellationToken token);
}
