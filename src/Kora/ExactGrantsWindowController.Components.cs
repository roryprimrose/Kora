using Kora.Application.Configuration;
using Kora.Core.Mcp;

namespace Kora;

internal sealed partial class ExactGrantsWindowController
{
    private readonly ArtifactUsePreferences? use;
    private readonly McpCapabilityPreferences? capabilities;
    private CustomizationWindowController? components;

    internal void BindComponents(CustomizationWindowController owner)
    {
        components = owner;
        owner.OpenSavedPermissions = source => OpenComponentPermissions(PermissionComponent.Link.From(source));
        owner.OpenCapabilityPermissions = (serverId, capability) =>
        {
            // External approvals may name a server without proving a capability kind or ID.
            var builtIn = string.Equals(serverId, KoraMcpCatalog.ServerId, StringComparison.Ordinal);
            OpenComponentPermissions(new(ServerId: serverId,
                ToolId: builtIn && capability.Kind == McpCapabilityKind.Tool ? capability.Id : null));
        };
    }

    private void OpenComponentPermissions(PermissionComponent.Link? link)
    {
        if (disposed || !ownsDesktop() || !main.CanRevealPrivatePresentation || !access.CanInspect) { return; }
        Close();
        Open(link: link);
    }

    private void UnbindComponents()
    {
        if (components is null) { return; }
        components.OpenSavedPermissions = null;
        components.OpenCapabilityPermissions = null;
        components = null;
    }
}
