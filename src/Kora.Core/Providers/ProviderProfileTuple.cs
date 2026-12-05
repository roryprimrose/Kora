using System.Text.Json.Serialization;
using Kora.Core.Hosting;

namespace Kora.Core.Providers;

/// <summary>
/// An exact provider choice that keeps every binding under which its fields were chosen; resolution enforces each one.
/// A positive <see cref="CatalogueRevision"/> binds the whole catalogue snapshot (schema-1 saved choices and captured
/// turn profiles). <see cref="ModelBinding"/> binds only the chosen model, so other catalogue changes keep it valid.
/// <see cref="ChosenPresentation"/> is the display-only fingerprint observed with that model binding.
/// </summary>
/// <remarks>Unset members are omitted so snapshot-bound tuples keep their established serialized bytes.</remarks>
public sealed record ProviderProfileTuple(ProviderService Service, ProviderAccountId Account,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] HostRevision CatalogueRevision,
    ProviderChoiceId Model, ProviderChoiceId Reasoning, ProviderChoiceId Context,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProviderModelBinding? ModelBinding = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChosenPresentation = null);
