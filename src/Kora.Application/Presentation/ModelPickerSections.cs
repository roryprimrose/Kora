using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>Which services' Other sections a picker surface has opened; presentation state that survives row rebuilds.</summary>
public sealed class ModelPickerSections
{
    private readonly HashSet<ProviderService> expanded = [];

    public bool IsExpanded(ProviderService service) => expanded.Contains(service);

    public void SetExpanded(ProviderService service, bool value)
    {
        if (value) { expanded.Add(service); }
        else { expanded.Remove(service); }
    }
}
