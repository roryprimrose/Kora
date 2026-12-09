using Kora.Application.Configuration;
using Kora.Core.Actions;
using Kora.Core.Mcp;
using Kora.Core.Tools;

namespace Kora.Application.Catalogues;

/// <summary>Host-authored bindings permit only requests for the bound workflow, never its trusted decision.</summary>
public sealed class ModelRequestAllowlist
{
    public sealed record Binding(string ToolId, string ActionId);

    // Neither candidate tool currently has a matching, non-pending workflow descriptor.
    public static ModelRequestAllowlist Default { get; } = new([]);

    private readonly Dictionary<string, Binding> bindings = new(StringComparer.Ordinal);
    private readonly Func<string, ActionDescriptor?> resolveDescriptor;

    public ModelRequestAllowlist(IEnumerable<Binding> bindings, Func<string, ActionDescriptor?>? resolveDescriptor = null)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        this.resolveDescriptor = resolveDescriptor ?? FindDescriptor;
        foreach (var binding in bindings)
        {
            if (!KoraMcpCatalog.ToolIds.Contains(binding.ToolId, StringComparer.Ordinal)
                || MaintenanceTools.FindExact(binding.ToolId) is not null
                || !IsRequestable(binding))
            { throw new ArgumentException("A binding requires an existing built-in tool and an admitted workflow descriptor.", nameof(bindings)); }
            this.bindings.Add(binding.ToolId, binding);
        }
    }

    public IReadOnlyList<Binding> Admitted(McpCapabilityPreferences preferences) =>
        bindings.Values.Where(binding => IsAdmitted(binding, preferences)).ToArray();

    internal bool AllowsTool(string toolId, McpCapabilityPreferences preferences) =>
        !bindings.TryGetValue(toolId, out var binding) || IsAdmitted(binding, preferences);

    private bool IsAdmitted(Binding binding, McpCapabilityPreferences preferences) =>
        preferences.IsToolEnabled(KoraMcpCatalog.ServerId, binding.ToolId) && IsRequestable(binding);

    private bool IsRequestable(Binding binding)
    {
        var descriptor = resolveDescriptor(binding.ActionId);
        return descriptor is not null && string.Equals(descriptor.Id, binding.ActionId, StringComparison.Ordinal)
            && ActionModelAdmission.CanRequest(descriptor);
    }

    private static ActionDescriptor? FindDescriptor(string id) =>
        VoiceActionCatalogue.Descriptors.SingleOrDefault(descriptor =>
            string.Equals(descriptor.Id, id, StringComparison.Ordinal));
}
