using System.Globalization;
using System.Collections.ObjectModel;
using Kora.Application.Infrastructure;
using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>
/// One service group: availability and recovery text when its models cannot be listed, default rows, then Pinned and a
/// collapsible Other section. Other stays expanded while searching or when nothing in the group is pinned.
/// </summary>
public sealed class ChatModelGroup(ProviderService service, string title, string? status, IReadOnlyList<ChatModelRow> defaults,
    IReadOnlyList<ChatModelRow> pinned, IReadOnlyList<ChatModelRow> other, bool searching, ModelPickerSections sections,
    bool settings = false) : ObservableObject
{
    private string? status = status;
    private bool searching = searching;
    private readonly ObservableCollection<ChatModelRow> defaults = new(defaults);
    private readonly ObservableCollection<ChatModelRow> pinned = new(pinned);
    private readonly ObservableCollection<ChatModelRow> other = new(other);
    public ProviderService Service { get; } = service;
    public string Title { get; } = title;
    public string? Status => status;
    internal enum RecoveryAction { None, CheckAvailability, SignIn, SignInAgain }
    internal RecoveryAction Recovery { get; init; }
    internal Kora.Core.Authorization.WorkSessionAuthorization? Session { get; init; }
    public string? RecoveryLabel => Recovery switch
    {
        RecoveryAction.CheckAvailability => "Check availability",
        RecoveryAction.SignIn => Service == ProviderService.Copilot ? "Sign in with GitHub" : "Sign in to Claude",
        RecoveryAction.SignInAgain => "Sign in again",
        _ => null,
    };
    public string? RecoveryName => Recovery is RecoveryAction.CheckAvailability or RecoveryAction.SignInAgain
        ? RecoveryLabel + " · " + SettingsText.Service(Service) : RecoveryLabel;
    public IReadOnlyList<ChatModelRow> Defaults => defaults;
    public IReadOnlyList<ChatModelRow> Pinned => pinned;
    public IReadOnlyList<ChatModelRow> Other => other;
    public bool IsSettings { get; } = settings;
    public bool IsServiceSection => IsSettings && Service != ProviderService.Unset;
    public bool IsPlainGroup => !IsServiceSection;
    public bool ServiceExpanded
    {
        get => searching || !sections.IsExpanded(Service);
        set { if (!searching) { sections.SetExpanded(Service, !value); } }
    }
    public IReadOnlyList<ChatModelRow> Rows => [.. Defaults, .. Pinned, .. Other];
    public bool HasPinned => Pinned.Count != 0;
    public bool CollapsibleOther => HasPinned && !searching && Other.Count != 0;
    public bool PlainOther => !CollapsibleOther;
    public string OtherTitle => "Other models (" + Other.Count.ToString(CultureInfo.InvariantCulture) + ")";

    public bool OtherExpanded
    {
        get => sections.IsExpanded(Service);
        set => sections.SetExpanded(Service, value);
    }

    /// <summary>Keeps unchanged keyed Settings rows and expansion owners while cached presentation changes.</summary>
    public void UpdateSettings(ChatModelGroup next)
    {
        if (!IsSettings || !next.IsSettings || Service != next.Service)
        { throw new InvalidOperationException("Only matching Settings groups can be updated in place."); }
        SetProperty(ref status, next.Status, nameof(Status));
        searching = next.searching;
        Update(defaults, next.Defaults);
        Update(pinned, next.Pinned);
        Update(other, next.Other);
        OnPropertyChanged(nameof(ServiceExpanded));
        OnPropertyChanged(nameof(Rows));
    }

    private static void Update(ObservableCollection<ChatModelRow> target, IReadOnlyList<ChatModelRow> next)
    {
        for (var index = 0; index < next.Count; index++)
        {
            var row = next[index];
            var existing = target.FirstOrDefault(item => item.SameIdentity(row));
            if (existing is null) { target.Insert(index, row); }
            else
            {
                var previous = target.IndexOf(existing);
                if (previous != index) { target.Move(previous, index); }
                var sameSnapshot = existing.SettingsSnapshot is null && row.SettingsSnapshot is null
                    || existing.SettingsSnapshot is { } before && row.SettingsSnapshot is { } after
                    && string.Equals(before.App.Serialize(), after.App.Serialize(), StringComparison.Ordinal)
                    && ReferenceEquals(before.Observation.For(row.Service), after.Observation.For(row.Service));
                if (!sameSnapshot || existing with { SettingsSnapshot = null } != row with { SettingsSnapshot = null })
                { target[index] = row; }
            }
        }
        while (target.Count > next.Count) { target.RemoveAt(target.Count - 1); }
    }
}
