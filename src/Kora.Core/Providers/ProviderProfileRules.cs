using System.Text;
using Kora.Core.Dependencies;

namespace Kora.Core.Providers;

public static class ProviderProfileRules
{
    public const int MaximumNoticeBytes = 1024;
    public const int MaximumCostMultiplier = 1000;

    // Enum values outlive selectable providers in saved settings, pins and catalogue observations.
    public static IReadOnlyList<ProviderService> ActiveServices { get; } =
        Array.AsReadOnly<ProviderService>([ProviderService.Local, ProviderService.Copilot, ProviderService.Claude]);
    public static IReadOnlyList<ProviderService> ServiceChoices { get; } =
        Array.AsReadOnly<ProviderService>([ProviderService.Unset, .. ActiveServices]);

    public static ProviderService InitialService(LocalProviderInstallation installation) =>
        installation == LocalProviderInstallation.Installed ? ProviderService.Local : ProviderService.Unset;

    public static ProviderProfileTuple ReplaceField(ProviderProfileTuple tuple, ProviderProfileField field, ProviderChoiceId id)
    {
        ValidateTuple(tuple);
        ArgumentNullException.ThrowIfNull(id);
        // A model binding certifies one model and its options, so edits start from a captured catalogue snapshot.
        if (!IsSnapshotBound(tuple) || tuple.ModelBinding is not null)
        { throw new InvalidDataException("Replace provider fields only on a captured catalogue snapshot."); }
        return field switch
        {
            ProviderProfileField.Model => tuple with { Model = id },
            ProviderProfileField.Reasoning => tuple with { Reasoning = id },
            ProviderProfileField.Context => tuple with { Context = id },
            _ => throw new ArgumentOutOfRangeException(nameof(field)),
        };
    }

    public static void ValidateId(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.Any(character => character is < '!' or > '~'))
        { throw new InvalidDataException("Provider IDs must be exact bounded opaque ASCII values."); }
    }

    public static void ValidateTuple(ProviderProfileTuple? tuple)
    {
        if (tuple is null || tuple.Service is not (ProviderService.Local or ProviderService.Copilot or ProviderService.Claude or ProviderService.Codex)
            || tuple.Account is null || !IsSnapshotBound(tuple) && tuple.ModelBinding is null
            || (tuple.ModelBinding is null) != (tuple.ChosenPresentation is null)
            || tuple.ChosenPresentation is { } presentation && !ProviderModelBinding.IsDigest(presentation)
            || tuple.Model is null || tuple.Reasoning is null || tuple.Context is null)
        { throw new InvalidDataException("A complete account/catalogue-bound provider tuple is required."); }
    }

    /// <summary>True when the whole-catalogue revision rule applies to the tuple.</summary>
    public static bool IsSnapshotBound(ProviderProfileTuple tuple) => tuple.CatalogueRevision.Value > 0;

    /// <summary>
    /// The option filled in when a model is chosen without picking this control: the retained exact ID while it is still
    /// offered, otherwise the only offered option, otherwise the service's one provider default. A control with several
    /// options and no provider default returns null, so the user chooses and no value is invented.
    /// </summary>
    public static ProviderProfileOption? Prefill(IReadOnlyList<ProviderProfileOption> options, ProviderChoiceId? retained)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.FirstOrDefault(option => option.Id == retained)
            ?? (options.Count == 1 ? options[0] : options.FirstOrDefault(option => option.ProviderDefault));
    }

    public static void ValidateCatalogue(ProviderCapabilityCatalogue catalogue)
    {
        if (catalogue.Service is not (ProviderService.Local or ProviderService.Copilot or ProviderService.Claude or ProviderService.Codex)
            || !Enum.IsDefined(catalogue.Status) || catalogue.Revision.Value <= 0 || catalogue.ValidUntil <= catalogue.ObservedAt
            || catalogue.Models.Count > 64 || catalogue.Models.Select(model => model.Id).Distinct().Count() != catalogue.Models.Count
            || catalogue.Models.Select(model => model.Selection).Distinct().Count() != catalogue.Models.Count
            || catalogue.Models.Any(model => model.Binding is null)
            || catalogue.Models.Select(model => model.Binding).Distinct().Count() != catalogue.Models.Count
            || catalogue.Status != ProviderCatalogueStatus.Current && catalogue.Models.Count != 0
            || catalogue.Status == ProviderCatalogueStatus.Current && catalogue.Account is null)
        { throw new InvalidDataException("The provider catalogue is inconsistent or incomplete."); }
        foreach (var model in catalogue.Models)
        {
            ValidateLabel(model.Label);
            if (model.Notice is { } notice) { ValidateText(notice, MaximumNoticeBytes); }
            if (model.CostMultiplier is < 0 or > MaximumCostMultiplier)
            { throw new InvalidDataException("Provider cost multipliers must be bounded non-negative values."); }
            if (model.Id is null || !model.Selection.IsValid || model.Selection.Revision != catalogue.Revision || ServiceFor(model.Selection.Provider) != catalogue.Service)
            { throw new InvalidDataException("The catalogue model belongs to another service."); }
            ValidateOptions(model.Reasoning, context: false);
            ValidateOptions(model.Context, context: true);
        }
    }

    private static void ValidateOptions(IReadOnlyList<ProviderProfileOption> options, bool context)
    {
        if (options.Count is < 1 or > 16 || options.Select(option => option.Id).Distinct().Count() != options.Count)
        { throw new InvalidDataException("Catalogue options are incomplete, duplicate or exceed their bound."); }
        if (options.Count != 1 && options.Any(option => option.ProviderManaged))
        { throw new InvalidDataException("Provider-managed controls must advertise one fixed exact value, not selectable substitutes."); }
        if (options.Count(option => option.ProviderDefault) > 1)
        { throw new InvalidDataException("A control advertises at most one provider default."); }
        foreach (var option in options)
        {
            ValidateLabel(option.Label);
            if (option.Id is null || option.InputTokenLimit is <= 0
                || !context && option.InputTokenLimit is not null
                || option.ProviderManaged && option.InputTokenLimit is not null)
            { throw new InvalidDataException("Invalid provider-managed or input budget option."); }
        }
    }

    private static void ValidateLabel(string label) => ValidateText(label, 256);

    private static void ValidateText(string text, int maximumBytes)
    {
        if (string.IsNullOrWhiteSpace(text) || Encoding.UTF8.GetByteCount(text) > maximumBytes || text.Any(char.IsControl))
        { throw new InvalidDataException("Provider display text must be bounded inert text."); }
    }

    public static ProviderService ServiceFor(ModelProviderIdentity provider) => provider switch
    {
        ModelProviderIdentity.Ollama => ProviderService.Local,
        ModelProviderIdentity.Copilot => ProviderService.Copilot,
        ModelProviderIdentity.Claude => ProviderService.Claude,
        ModelProviderIdentity.Codex => ProviderService.Codex,
        _ => ProviderService.Unset,
    };

    public static ProviderCatalogueModel? Resolve(ProviderProfileTuple? tuple, ProviderCapabilityCatalogue catalogue, DateTimeOffset now)
    {
        if (tuple is null || !catalogue.IsCurrent(now) || tuple.Service != catalogue.Service
            || tuple.Account != catalogue.Account || IsSnapshotBound(tuple) && tuple.CatalogueRevision != catalogue.Revision)
        { return null; }
        return catalogue.Models.SingleOrDefault(model => model.Id == tuple.Model
            && (tuple.ModelBinding is null || tuple.ModelBinding == model.Binding)
            && model.Reasoning.Any(option => option.Id == tuple.Reasoning) && model.Context.Any(option => option.Id == tuple.Context));
    }

    /// <summary>
    /// Captures a resolving choice as an exact snapshot of the current catalogue revision. Turn admission, dispatch,
    /// review fences and prepared execution accounts use this snapshot identity, never a saved model binding.
    /// </summary>
    public static ProviderProfileTuple? Capture(ProviderProfileTuple? tuple, ProviderCapabilityCatalogue catalogue, DateTimeOffset now) =>
        Resolve(tuple, catalogue, now) is null ? null
            : new(tuple!.Service, tuple.Account, catalogue.Revision, tuple.Model, tuple.Reasoning, tuple.Context);

    /// <summary>
    /// Binds a resolving choice to its model for an explicit save, so it outlives unrelated catalogue changes. Only an
    /// explicit save upgrades a schema-1 choice; nothing is rebound automatically.
    /// </summary>
    public static ProviderProfileTuple? Bind(ProviderProfileTuple? tuple, ProviderCapabilityCatalogue catalogue, DateTimeOffset now) =>
        Resolve(tuple, catalogue, now) is not { } model ? null
            : new(tuple!.Service, tuple.Account, default, tuple.Model, tuple.Reasoning, tuple.Context,
                model.Binding, ProviderModelBinding.Presentation(model));

    /// <summary>
    /// A non-blocking notice: the resolving model's display-only notice or cost changed since it was chosen. It never
    /// affects resolution or admission.
    /// </summary>
    public static bool PresentationChanged(ProviderProfileTuple? tuple, ProviderCapabilityCatalogue catalogue, DateTimeOffset now) =>
        tuple?.ChosenPresentation is { } chosen && Resolve(tuple, catalogue, now) is { } model
        && !string.Equals(chosen, ProviderModelBinding.Presentation(model), StringComparison.Ordinal);

    /// <summary>True when both tuples name the same exact service, account, model and options, whatever their bindings.</summary>
    public static bool SameChoice(ProviderProfileTuple? left, ProviderProfileTuple? right) =>
        left is not null && right is not null && left.Service == right.Service && left.Account == right.Account
        && left.Model == right.Model && left.Reasoning == right.Reasoning && left.Context == right.Context;

    /// <summary>
    /// Keeps every binding when fields chosen under <paramref name="other"/> are combined with <paramref name="binding"/>:
    /// a different account or conflicting revision or model binding is a conflict, never a reinterpretation. Another
    /// model's binding certifies that model only and does not carry over.
    /// </summary>
    public static ProviderProfileTuple? Combine(ProviderProfileTuple binding, ProviderProfileTuple other)
    {
        ValidateTuple(binding);
        ValidateTuple(other);
        var sameModel = other.Model == binding.Model;
        if (binding.Service != other.Service || binding.Account != other.Account
            || IsSnapshotBound(binding) && IsSnapshotBound(other) && binding.CatalogueRevision != other.CatalogueRevision
            || sameModel && binding.ModelBinding is not null && other.ModelBinding is not null && binding.ModelBinding != other.ModelBinding)
        { return null; }
        var carried = binding.ModelBinding is null && sameModel ? other : binding;
        return binding with
        {
            CatalogueRevision = IsSnapshotBound(binding) ? binding.CatalogueRevision : other.CatalogueRevision,
            ModelBinding = carried.ModelBinding,
            ChosenPresentation = carried.ChosenPresentation,
        };
    }

    /// <summary>Explains why a service's choice resolves or not. Available always agrees with <see cref="Resolve"/>.</summary>
    public static ProviderSelectionAvailability Explain(ProviderService service, ProviderProfileTuple? tuple,
        ProviderCatalogueObservation observation, DateTimeOffset now)
    {
        if (tuple is not null && tuple.Service != service)
        { throw new InvalidDataException("A provider choice can only be explained for its own service."); }
        if (service == ProviderService.Unset) { return ProviderSelectionAvailability.ServiceUnset; }
        if (service == ProviderService.Codex) { return ProviderSelectionAvailability.ServiceUnavailable; }
        if (service == ProviderService.Local && observation.Installation != LocalProviderInstallation.Installed)
        { return ProviderSelectionAvailability.LocalNotInstalled; }
        var catalogue = observation.For(service);
        if (catalogue.Status == ProviderCatalogueStatus.Unavailable) { return ProviderSelectionAvailability.ServiceUnavailable; }
        if (catalogue.Status == ProviderCatalogueStatus.AuthenticationRequired) { return ProviderSelectionAvailability.SignInRequired; }
        if (!catalogue.IsCurrent(now)) { return ProviderSelectionAvailability.CatalogueExpired; }
        if (tuple is null) { return ProviderSelectionAvailability.NoSavedChoice; }
        if (tuple.Account != catalogue.Account) { return ProviderSelectionAvailability.AccountChanged; }
        var model = catalogue.Models.SingleOrDefault(item => item.Id == tuple.Model);
        if (model is null) { return ProviderSelectionAvailability.ModelNotOffered; }
        if (!model.Reasoning.Any(option => option.Id == tuple.Reasoning) || !model.Context.Any(option => option.Id == tuple.Context))
        { return ProviderSelectionAvailability.OptionNotOffered; }
        if (Resolve(tuple, catalogue, now) is not null) { return ProviderSelectionAvailability.Available; }
        return IsSnapshotBound(tuple) && tuple.CatalogueRevision != catalogue.Revision
            ? ProviderSelectionAvailability.CatalogueChanged : ProviderSelectionAvailability.ModelChanged;
    }
}
