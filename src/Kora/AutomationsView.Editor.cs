using System.Globalization;

using Kora.Application.Hosting;
using Kora.Application.Presentation;
using Kora.Core.Automations;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Providers;

namespace Kora;

internal sealed partial class AutomationsView
{
    private sealed record ServiceChoice(ProviderService Service)
    {
        public override string ToString() => SettingsText.Service(Service);
        public string Processing => Service == ProviderService.Local ? "This model runs on this PC."
            : $"Runs use the current {this} account. If it changes, Kora won't switch accounts automatically.";
    }

    private ServiceChoice[] Services { get; } = [.. ProviderProfileRules.ActiveServices.Select(service => new ServiceChoice(service))];

    private void BindEditor()
    {
        Frequency.SelectionChanged += (_, _) =>
        {
            DelayFields.IsVisible = Frequency.SelectedItem == Elapsed;
            ClockFields.IsVisible = !DelayFields.IsVisible;
            DateFields.IsVisible = Frequency.SelectedItem == Absolute;
            ZoneExplanation.IsVisible = !DateFields.IsVisible;
        };
        Service.ItemsSource = Services;
        Service.SelectionChanged += (_, _) => PopulateModels(null);
        Model.SelectionChanged += (_, _) => PopulateOptions(null);
        RefreshModels.Click += (_, _) => CheckAvailability();
    }

    private void Edit(AutomationEntry? entry, bool changeModel = false)
    {
        if (!CanReview() || !Overview.IsVisible) { return; }
        Start(async (current, token) =>
        {
            var snapshot = await catalogue.ObserveAsync(token);
            if (!current()) { return; }
            var initial = entry?.Draft.Model;
            if (entry is null)
            {
                try
                {
                    var defaults = preferences.Load();
                    initial = defaults?.For(defaults.Service);
                }
                catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    Notify("Kora couldn't confirm your new chat defaults. Check Settings > Models before creating an automation.");
                    return;
                }
            }
            if (!current()) { return; }
            editing = entry;
            observation = snapshot;
            AutomationName.Text = entry?.Draft.Name;
            Prompt.Text = entry?.Draft.Prompt;
            SetSchedule(entry?.Draft.Schedule);
            Service.SelectedItem = Services.SingleOrDefault(item => item.Service == initial?.Service);
            PopulateModels(initial);
            ShowPage(Editor, changeModel ? Service : AutomationName);
        });
    }

    private void SetSchedule(AutomationSchedule? schedule)
    {
        var zone = schedule is null ? time.LocalTimeZone : TimeZoneInfo.FindSystemTimeZoneById(schedule.TimeZoneId);
        var zones = TimeZoneInfo.GetSystemTimeZones();
        Zone.ItemsSource = zones.Any(item => string.Equals(item.Id, zone.Id, StringComparison.Ordinal)) ? zones : zones.Prepend(zone).ToArray();
        Zone.SelectedItem = zones.FirstOrDefault(item => string.Equals(item.Id, zone.Id, StringComparison.Ordinal)) ?? zone;
        Frequency.SelectedItem = schedule?.Frequency switch
        {
            null => Elapsed,
            AutomationFrequency.Once => Absolute,
            AutomationFrequency.Daily => EveryDay,
            AutomationFrequency.Weekdays => Weekdays,
            _ => throw new InvalidDataException("Unknown schedule."),
        };
        Minutes.Text = "30";
        var local = TimeZoneInfo.ConvertTime(schedule?.OnceUtc ?? time.GetUtcNow(), zone);
        RunDate.SelectedDate = local.Date;
        RunTime.SelectedTime = schedule?.LocalTime?.ToTimeSpan() ?? new TimeSpan(local.Hour, local.Minute, 0);
    }

    private AutomationSchedule? ReadSchedule(DateTimeOffset now)
    {
        if (Frequency.SelectedItem == Elapsed)
        {
            if (!int.TryParse(Minutes.Text, NumberStyles.None, CultureInfo.CurrentCulture, out var minutes)
                || minutes <= 0 || minutes > (DateTimeOffset.MaxValue - now).TotalMinutes)
            { Notify("Enter a positive whole number of minutes within the calendar range."); return null; }
            return new(AutomationFrequency.Once, time.LocalTimeZone.Id, now.AddMinutes(minutes));
        }
        if (RunTime.SelectedTime is not { } clock || Zone.SelectedItem is not TimeZoneInfo zone)
        { Notify("Choose a time and time zone."); return null; }
        var local = TimeOnly.FromTimeSpan(clock);
        if (Frequency.SelectedItem == EveryDay) { return new(AutomationFrequency.Daily, zone.Id, LocalTime: local); }
        if (Frequency.SelectedItem == Weekdays) { return new(AutomationFrequency.Weekdays, zone.Id, LocalTime: local); }
        if (Frequency.SelectedItem != Absolute || RunDate.SelectedDate is not { } date)
        { Notify("Choose a date for this run."); return null; }
        // A delay or an earlier review may include seconds or the second occurrence of a repeated hour.
        if (editing?.Draft.Schedule is { OnceUtc: { } instant } saved && string.Equals(saved.TimeZoneId, zone.Id, StringComparison.Ordinal))
        {
            var previous = TimeZoneInfo.ConvertTime(instant, zone);
            if (previous.Date == date.Date && previous.Hour == local.Hour && previous.Minute == local.Minute)
            { return saved; }
        }
        if (AutomationSchedule.ResolveLocal(DateOnly.FromDateTime(date), local, zone.Id) is not { } once)
        { Notify("The clock skips this time in the selected zone. Choose another time."); return null; }
        return new(AutomationFrequency.Once, zone.Id, once);
    }

    private void PopulateModels(ProviderProfileTuple? initial)
    {
        Model.ItemsSource = null;
        ModeWarning.Text = null;
        if (Service.SelectedItem is not ServiceChoice choice || observation is null)
        { ModelHelp.Text = "Choose a service and a model for this automation."; return; }
        var service = choice.Service;
        ModeWarning.Text = ProcessingWarning(service);
        var now = time.GetUtcNow();
        var available = ProviderProfileRules.Explain(service, null, observation, now);
        if (available != ProviderSelectionAvailability.NoSavedChoice)
        {
            ModelHelp.Text = Issue(service, available)
                + " Choose Check availability after checking Settings > Models.";
            return;
        }
        var source = observation.For(service);
        Model.ItemsSource = ChatModelPicker.OrderForDisplay(source.Models, observation).ToArray();
        ModelHelp.Text = source.Models.Count == 0 ? "This service offered no models. Check Settings > Models or choose another service."
            : choice.Processing;
        if (initial is null) { return; }
        if (ProviderProfileRules.Resolve(initial, source, now) is not { } model)
        {
            ModelHelp.Text = Issue(service, ProviderProfileRules.Explain(service, initial, observation, now))
                + " Choose an available model below.";
            return;
        }
        Model.SelectedItem = model;
        PopulateOptions(initial);
    }

    private string? ProcessingWarning(ProviderService service)
    {
        ModelProviderMode mode;
        try { mode = newSessionMode(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentOutOfRangeException or InvalidOperationException)
        { mode = ModelProviderMode.Unknown; }
        if (ScheduledConversation.Allows(mode, service)) { return null; }
        const string setting = "Settings > Models > For new chats > AI service mode for new sessions";
        if (mode == ModelProviderMode.Unknown)
        { return $"Kora can't confirm whether this automation can run. Choose Refresh from the actions menu in {setting}."; }
        return $"With {SettingsText.ProviderMode(mode)}, Kora can't send this prompt online automatically. "
            + $"Choose an on-device model or select Prefer online in {setting}. That setting affects all new sessions.";
    }

    private void PopulateOptions(ProviderProfileTuple? initial)
    {
        var selected = Model.SelectedItem as ProviderCatalogueModel;
        Effort.ItemsSource = selected?.Reasoning;
        ContextSize.ItemsSource = selected?.Context;
        ModelNotice.Text = ModelSelectionText.Notice(selected?.Notice, CultureInfo.CurrentCulture);
        if (selected is null) { return; }
        if (initial is null && Service.SelectedItem is ServiceChoice choice) { ModelHelp.Text = choice.Processing; }
        Effort.SelectedItem = ProviderProfileRules.Prefill(selected.Reasoning, initial?.Reasoning);
        ContextSize.SelectedItem = ProviderProfileRules.Prefill(selected.Context, initial?.Context);
        if (selected.CostMultiplier is { } cost)
        { ModelNotice.Text = $"Cost multiplier: {cost:0.##}x. " + ModelNotice.Text; }
    }

    private string? Availability(ProviderProfileTuple model, ProviderCatalogueObservation snapshot)
    {
        var now = time.GetUtcNow();
        var state = ProviderProfileRules.Explain(model.Service, model, snapshot, now);
        if (state != ProviderSelectionAvailability.Available)
        {
            return Issue(model.Service, state) + " Choose Change model to update future runs.";
        }
        var resolved = ProviderProfileRules.Resolve(model, snapshot.For(model.Service), now);
        return ModelSelectionText.Notice(resolved?.Notice, CultureInfo.CurrentCulture);
    }

    private string Issue(ProviderService service, ProviderSelectionAvailability state)
    {
        var name = SettingsText.Service(service);
        if (state == ProviderSelectionAvailability.ServiceUnavailable && service != ProviderService.Local)
        {
            if (!host.CanObserveChatModelExecution) { return "Kora couldn't confirm whether online models are allowed. Check Settings > Models."; }
            if (!host.HostedModelsEnabled) { return "Online models are off. Check Settings > Models > All chats."; }
            var account = service == ProviderService.Copilot ? host.CopilotPickerAccount : host.ClaudePickerAccount;
            if (account is HostedModelAccount.SignedOut or HostedModelAccount.SignInAgain)
            { return $"Sign in under Settings > Models > {name} to use this account."; }
        }
        return ModelSelectionText.Unavailable(name, service, state);
    }

    private ProviderProfileTuple? SelectedModel(DateTimeOffset now)
    {
        if (Service.SelectedItem is not ServiceChoice choice || Model.SelectedItem is not ProviderCatalogueModel model
            || Effort.SelectedItem is not ProviderProfileOption effort || ContextSize.SelectedItem is not ProviderProfileOption context
            || observation?.For(choice.Service) is not { Account: { } account } source || !source.Models.Contains(model))
        { return null; }
        return ProviderProfileRules.Bind(new(choice.Service, account, source.Revision, model.Id, effort.Id, context.Id), source, now);
    }

    private void CheckAvailability()
    {
        if (!CanReview() || !Editor.IsVisible) { return; }
        if (Service.SelectedItem is not ServiceChoice choice) { Notify("Choose the service you want to check."); return; }
        var selected = SelectedModel(time.GetUtcNow());
        Start(async (current, token) =>
        {
            ModelHelp.Text = $"Checking {choice} models on this PC.";
            Service.IsEnabled = Model.IsEnabled = Effort.IsEnabled = ContextSize.IsEnabled = false;
            RefreshModels.IsEnabled = Review.IsEnabled = false;
            try
            {
                var updated = catalogue is IProviderCapabilityRefresh refresh
                    ? await refresh.RefreshAsync(choice.Service, current, token)
                    : await catalogue.ObserveAsync(token);
                if (!current() || !ReferenceEquals(Service.SelectedItem, choice) || !Editor.IsVisible) { return; }
                observation = updated;
                PopulateModels(selected);
            }
            catch (InvalidOperationException) when (current())
            { ModelHelp.Text = $"Kora couldn't check {choice}. Check access and sign-in under Settings > Models."; }
            finally
            {
                Service.IsEnabled = Model.IsEnabled = Effort.IsEnabled = ContextSize.IsEnabled = true;
                RefreshModels.IsEnabled = Review.IsEnabled = true;
            }
        });
    }

    private void ReviewDraft()
    {
        if (!CanReview() || !Editor.IsVisible) { return; }
        var now = time.GetUtcNow();
        if (ReadSchedule(now) is not { } schedule) { return; }
        if (schedule.NextAfter(now) is not { } next)
        { Notify("That time has passed. Choose a future date and time."); return; }
        if (SelectedModel(now) is not { } model)
        { Notify("Choose an available service, model, effort and context size. Use Check availability to update the list."); return; }
        var draft = new AutomationDraft(AutomationName.Text?.Trim() ?? string.Empty, Prompt.Text ?? string.Empty, schedule, model);
        try { draft.Validate(); }
        catch (ConversationCredentialException)
        { Notify("Remove passwords, keys or other credentials from the name and prompt."); return; }
        catch (InvalidDataException)
        { Notify("Enter a one-line name of up to 120 characters and a prompt of up to 4,096 characters without control characters."); return; }
        var action = editing is null ? AutomationAction.Create : AutomationAction.Edit;
        ShowReview(new(action, editing?.Id, editing?.Revision, draft, ReviewedNextUtc: next), draft, next,
            "Save automation", editing?.Paused == true
                ? "This automation will stay paused. The time below applies only if you resume before then."
                : "Saving won't send the prompt now. Changes apply only to future runs.");
    }
}
