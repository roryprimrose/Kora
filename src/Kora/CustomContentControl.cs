using Kora.Application.Definitions;
using Kora.Core.Customizations;

namespace Kora;

// Settings turns an item on or off with a single switch. The switch is the user's confirmation, so the
// management service's review step accepts it; the exact-revision binding and audit are unchanged.
internal sealed class CustomContentControl(CustomizationManagementService management, Func<bool> hostReady) : ICustomContentControl
{
    public event EventHandler? Changed
    {
        add => management.UseChanged += value;
        remove => management.UseChanged -= value;
    }

    public async Task<IReadOnlyList<CustomizationSource>> List(Func<bool> eligible, CancellationToken token)
    {
        var disk = await management.List(() => hostReady() && eligible(), token).ConfigureAwait(false);
        return [.. BuiltInCustomizations.Load().Select(snapshot => snapshot.Source), .. disk];
    }

    public bool IsDisabled(CustomizationSource source) => management.IsDisabled(source);

    public Task SetDisabled(CustomizationSource source, bool disabled, Func<bool> eligible, CancellationToken token) =>
        management.SetDisabled(source, disabled, static (_, _) => Task.FromResult(true),
            () => hostReady() && eligible(), token);
}
