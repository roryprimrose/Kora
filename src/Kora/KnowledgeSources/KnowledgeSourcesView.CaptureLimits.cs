using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Kora.Application.Configuration;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.KnowledgeSources;

namespace Kora.KnowledgeSources;

internal sealed partial class KnowledgeSourcesView
{
    private readonly KnowledgeSourceCaptureLimitsConfigurationService? captureLimits;
    private KnowledgeSourceCaptureLimitsReview? captureLimitsReview;
    private readonly StackPanel limitEditor = new() { Spacing = 6, IsVisible = false };
    private readonly TextBox limitFiles = new();
    private readonly TextBox limitPerFile = new();
    private readonly TextBox limitCombined = new();

    private void BindCaptureLimits(WrapPanel actions)
    {
        var show = Button("Show limits", () =>
        {
            var selected = Selected();
            return GetCaptureLimitsAsync(selected.Name, Eligible, selected);
        });
        show.IsVisible = false;
        sources.SelectionChanged += (_, _) => show.IsVisible = sources.SelectedItems?.Count == 1;
        actions.Children.Add(show);
        body.Children.Add(limitEditor);
        var maximum = KnowledgeSourceCaptureLimits.HardMaximum;
        AddField(limitFiles, "Maximum number of files", maximum.MaximumFiles);
        AddField(limitPerFile, "Maximum bytes per file", maximum.MaximumFileBytes);
        AddField(limitCombined, "Maximum total bytes", maximum.MaximumCombinedBytes);
        var changes = new WrapPanel();
        limitEditor.Children.Add(changes);
        changes.Children.Add(Button("Lower limits", () =>
        {
            if (!int.TryParse(limitFiles.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                || !long.TryParse(limitPerFile.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var perFile)
                || !long.TryParse(limitCombined.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var combined)
                || count < 1 || count > maximum.MaximumFiles || perFile < 1 || perFile > maximum.MaximumFileBytes
                || combined < 1 || combined > maximum.MaximumCombinedBytes)
            {
                status.Text = "Enter a whole number in the range shown for each limit, then choose Lower limits.";
                return Task.CompletedTask;
            }
            var selected = Selected();
            return ReviewCaptureLimitsAsync(selected.Name, new(count, perFile, combined), Eligible, selected);
        }));
        changes.Children.Add(Button("Reset limits", () =>
        {
            var selected = Selected();
            return ReviewCaptureLimitsAsync(selected.Name, null, Eligible, selected);
        }));
        void AddField(TextBox field, string name, long upper)
        {
            limitEditor.Children.Add(new TextBlock { Text = $"{name} (1 to {upper})" });
            AutomationProperties.SetName(field, name);
            limitEditor.Children.Add(field);
            field.PropertyChanged += OnCaptureLimitFieldChanged;
        }
    }

    private void OnCaptureLimitFieldChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty && captureLimitsReview is not null) { CancelCaptureLimits(); }
    }

    internal Task OpenCaptureLimitsAsync(KnowledgeSourceCaptureLimitsCommand command, Func<bool> eligible)
    {
        var origin = HostActivity.RequireCurrent().Request.Origin;
        return RunAsync(async () =>
        {
            if (!eligible() || !Eligible()) { throw new InvalidOperationException("Source limits presentation admission changed."); }
            switch (command.Operation)
            {
                case "get": await GetCaptureLimitsAsync(command.Name, eligible); break;
                case "lower": await ReviewCaptureLimitsAsync(command.Name, command.Limits
                    ?? throw new InvalidDataException("Lower requires a complete limits tuple."), eligible); break;
                case "reset": await ReviewCaptureLimitsAsync(command.Name, null, eligible); break;
                case "confirm": await ConfirmCaptureLimitsAsync(eligible); break;
                case "cancel": CancelCaptureLimits(); break;
                default: throw new InvalidDataException("Unknown capture limits operation.");
            }
        }, origin);
    }

    private KnowledgeSourceCaptureLimitsConfigurationService LimitsService() => captureLimits
        ?? throw new InvalidOperationException("Source-specific capture limits configuration is unavailable.");

    private async Task GetCaptureLimitsAsync(string name, Func<bool> eligible, KnowledgeSource? expected = null)
    {
        RetirePresentation();
        var generation = epoch;
        var state = await LimitsService().GetAsync(name, () => Eligible() && eligible() && epoch == generation, lifetime.Token, expected);
        var desired = state.Saved ?? KnowledgeSourceCaptureLimits.HardMaximum;
        limitFiles.Text = desired.MaximumFiles.ToString(CultureInfo.InvariantCulture);
        limitPerFile.Text = desired.MaximumFileBytes.ToString(CultureInfo.InvariantCulture);
        limitCombined.Text = desired.MaximumCombinedBytes.ToString(CultureInfo.InvariantCulture);
        limitEditor.IsVisible = expected is not null;
        status.Text = $"'{state.Source.Name}' will use these limits at its next refresh: {Describe(desired)}"
            + $"{(state.Saved is null ? " (the defaults)" : string.Empty)}. "
            + $"Its current copy was made with: {Describe(state.Source.Folder.CaptureLimits)}.";
    }

    private async Task ReviewCaptureLimitsAsync(string name, KnowledgeSourceCaptureLimits? proposed, Func<bool> eligible,
        KnowledgeSource? expected = null)
    {
        RetirePresentation(keepLimitEditor: expected is not null);
        var generation = epoch;
        var admission = host.CaptureKnowledgeSourceAnswerEligibility(HostActivity.RequireCurrent().Request.Origin);
        var exact = await LimitsService().ReviewAsync(name, proposed,
            () => Eligible() && eligible() && admission() && epoch == generation, lifetime.Token, expected);
        captureLimitsReview = exact;
        status.Text = $"Change the limits for '{exact.Source.Name}'?\n"
            + $"{exact.Source.Folder.CanonicalPath}\n"
            + $"Now: {Describe(exact.Saved ?? KnowledgeSourceCaptureLimits.HardMaximum)}.\n"
            + $"New: {Describe(exact.Proposed ?? KnowledgeSourceCaptureLimits.HardMaximum)}"
            + (exact.Proposed is null ? " (back to the defaults)." : ".")
            + $"\nThe most allowed is {Describe(KnowledgeSourceCaptureLimits.HardMaximum)}. "
            + "The new limits apply the next time you refresh this source. If the folder is over a limit then, the refresh is rejected; "
            + "nothing is cut short. This expires in 2 minutes.";
        review.Children.Add(Button("Save limits", () => ConfirmCaptureLimitsAsync(Eligible)));
        review.Children.Add(Button("Cancel limit change", () => { CancelCaptureLimits(); return Task.CompletedTask; }));
    }

    private async Task ConfirmCaptureLimitsAsync(Func<bool> eligible)
    {
        var exact = captureLimitsReview ?? throw new InvalidOperationException("No current exact source limits review.");
        captureLimitsReview = null;
        await LimitsService().ConfirmAsync(exact, () => Eligible() && eligible(), lifetime.Token);
        RetirePresentation();
        status.Text = "Limits saved. They'll apply the next time you refresh this source.";
    }

    private void CancelCaptureLimits()
    {
        LimitsService().Cancel();
        RetirePresentation(keepLimitEditor: true);
        status.Text = "Limit change cancelled. Nothing was changed.";
    }

    private static string Describe(KnowledgeSourceCaptureLimits limits) =>
        $"{limits.MaximumFiles} files, {limits.MaximumFileBytes} bytes each, {limits.MaximumCombinedBytes} bytes in total";
}
