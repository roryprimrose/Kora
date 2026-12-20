using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kora.Core.Providers;

/// <summary>Exact sparse desired session policy. Null fields refer to the chat's captured defaults; a binding is not execution authority.</summary>
public sealed class SessionProviderOverrides
{
    public const int MaximumUtf8Bytes = 4096;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public SessionProviderOverrides(ProviderService? service = null, ProviderChoiceId? model = null,
        ProviderChoiceId? reasoning = null, ProviderChoiceId? context = null, ProviderProfileTuple? binding = null)
    {
        if (service is { } selected && !Enum.IsDefined(selected)
            || (model is not null || reasoning is not null || context is not null) != (binding is not null))
        { throw new InvalidDataException("Sparse provider choices require exact catalogue binding, or all dependent fields inherited."); }
        if (binding is not null)
        {
            ProviderProfileRules.ValidateTuple(binding);
            if (service is { } boundService && boundService != binding.Service
                || model is not null && model != binding.Model
                || reasoning is not null && reasoning != binding.Reasoning
                || context is not null && context != binding.Context)
            { throw new InvalidDataException("Sparse provider choices conflict with their original advertised binding."); }
        }
        Service = service;
        Model = model;
        Reasoning = reasoning;
        Context = context;
        Binding = binding;
    }

    public ProviderService? Service { get; }
    public ProviderChoiceId? Model { get; }
    public ProviderChoiceId? Reasoning { get; }
    public ProviderChoiceId? Context { get; }
    public ProviderProfileTuple? Binding { get; }
    public static SessionProviderOverrides Inherit { get; } = new();
    public ProviderService EffectiveService(ProviderProfilePreferences app) => Service ?? app.Service;

    public ProviderProfileTuple? ResolveDesired(ProviderProfilePreferences app)
    {
        var service = EffectiveService(app);
        var inherited = app.For(service);
        if (service == ProviderService.Unset) { return null; }
        if (Binding is not { } binding) { return inherited; }
        var model = Model ?? inherited?.Model;
        var reasoning = Reasoning ?? inherited?.Reasoning;
        var context = Context ?? inherited?.Context;
        // Dependent option IDs are model-specific; matching labels/IDs on another model cannot carry authority.
        if (binding.Service != service || model is null || reasoning is null || context is null || model != binding.Model) { return null; }
        var combined = Model is null || Reasoning is null || Context is null ? ProviderProfileRules.Combine(binding, inherited!) : binding;
        return combined is null ? null : combined with { Model = model, Reasoning = reasoning, Context = context };
    }

    /// <summary>Explains the effective choice; explicit fields that cannot combine with inherited ones are a conflict, not a missing choice.</summary>
    public ProviderSelectionAvailability Explain(ProviderProfilePreferences app, ProviderCatalogueObservation observation, DateTimeOffset now)
    {
        var service = EffectiveService(app);
        var tuple = ResolveDesired(app);
        return service != ProviderService.Unset && tuple is null && Binding is not null
            ? ProviderSelectionAvailability.SessionChoiceConflict
            : ProviderProfileRules.Explain(service, tuple, observation, now);
    }

    public SessionProviderOverrides Reset(SessionProviderField field)
    {
        if (!Enum.IsDefined(field)) { throw new InvalidDataException("Unknown session provider field."); }
        var model = field == SessionProviderField.Model ? null : Model;
        var reasoning = field == SessionProviderField.Reasoning ? null : Reasoning;
        var context = field == SessionProviderField.Context ? null : Context;
        return new(field == SessionProviderField.Service ? null : Service, model, reasoning, context,
            model is null && reasoning is null && context is null ? null : Binding);
    }

    public SessionProviderOverrides Select(ProviderProfileTuple binding, SessionProviderField? field)
    {
        ProviderProfileRules.ValidateTuple(binding);
        if (field == SessionProviderField.Service || field is { } selected && !Enum.IsDefined(selected))
        { throw new InvalidDataException("Tuple selection changes model/reasoning/context only."); }
        var preservesBoundField = field is not null && (field != SessionProviderField.Model && Model is not null
            || field != SessionProviderField.Reasoning && Reasoning is not null || field != SessionProviderField.Context && Context is not null);
        if (preservesBoundField)
        {
            // Construction requires a binding whenever any dependent field is explicit. Preserved fields keep the
            // binding they were chosen under, so a schema-1 revision stays enforced until the whole tuple is replaced.
            var previous = Binding!;
            var merged = previous.Model == binding.Model ? ProviderProfileRules.Combine(binding, previous) : null;
            binding = merged ?? throw new InvalidDataException("Reset dependent fields or explicitly replace the complete tuple; matching IDs cannot silently rebind other overrides.");
        }
        return new(Service, field is null or SessionProviderField.Model ? binding.Model : Model,
            field is null or SessionProviderField.Reasoning ? binding.Reasoning : Reasoning,
            field is null or SessionProviderField.Context ? binding.Context : Context, binding);
    }

    /// <summary>Schema 1 holds no binding or a snapshot-bound binding with the established bytes; schema 2 holds a model binding.</summary>
    public string Serialize() => JsonSerializer.Serialize(new Format(Binding?.ModelBinding is null ? 1 : 2,
        Service, Model, Reasoning, Context, Binding), JsonOptions);
    public static SessionProviderOverrides Parse(string text)
    {
        try
        {
            if (Encoding.UTF8.GetByteCount(text) > MaximumUtf8Bytes) { throw new InvalidDataException("Session provider policy exceeds its byte bound."); }
            var value = JsonSerializer.Deserialize<Format>(text, JsonOptions);
            if (value is null || value.Schema is not (1 or 2)) { throw new InvalidDataException("Unknown session provider policy format."); }
            var policy = new SessionProviderOverrides(value.Service, value.Model, value.Reasoning, value.Context, value.Binding);
            if (!string.Equals(policy.Serialize(), text, StringComparison.Ordinal)) { throw new InvalidDataException("Noncanonical session provider policy."); }
            return policy;
        }
        catch (JsonException exception) { throw new InvalidDataException("Malformed session provider policy.", exception); }
        catch (ArgumentException exception) { throw new InvalidDataException("Invalid session provider binding.", exception); }
    }

    private sealed record Format([property: JsonRequired] int Schema,
        [property: JsonRequired] ProviderService? Service, [property: JsonRequired] ProviderChoiceId? Model,
        [property: JsonRequired] ProviderChoiceId? Reasoning, [property: JsonRequired] ProviderChoiceId? Context,
        [property: JsonRequired] ProviderProfileTuple? Binding);
}
