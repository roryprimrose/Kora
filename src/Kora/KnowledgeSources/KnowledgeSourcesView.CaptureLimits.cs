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
    private readonly TextBox limitFiles = new() { Text = "32" };
    private readonly TextBox limitPerFile = new() { Text = "262144" };
    private readonly TextBox limitCombined = new() { Text = "1048576" };

    private void BindCaptureLimits()
    {
        body.Children.Add(new TextBlock { Text = "Limits for the selected source's next refresh: number of files, bytes per file and total bytes." });
        AutomationProperties.SetName(limitFiles, "Maximum number of files");
        AutomationProperties.SetName(limitPerFile, "Maximum bytes per file");
        AutomationProperties.SetName(limitCombined, "Maximum total bytes");
        body.Children.Add(limitFiles);
        body.Children.Add(limitPerFile);
        body.Children.Add(limitCombined);
        body.Children.Add(Button("Show limits", () =>
        {
            var selected = Selected();
            return GetCaptureLimitsAsync(selected.Name, Eligible, selected);
        }));
        body.Children.Add(Button("Lower limits", () =>
        {
            if (!int.TryParse(limitFiles.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                || !long.TryParse(limitPerFile.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var perFile)
                || !long.TryParse(limitCombined.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var combined))
            { throw new InvalidDataException("Enter three positive integer limits."); }
            var selected = Selected();
            return ReviewCaptureLimitsAsync(selected.Name, new(count, perFile, combined), Eligible, selected);
        }));
        body.Children.Add(Button("Reset limits", () =>
        {
            var selected = Selected();
            return ReviewCaptureLimitsAsync(selected.Name, null, Eligible, selected);
        }));
        limitFiles.PropertyChanged += OnCaptureLimitFieldChanged;
        limitPerFile.PropertyChanged += OnCaptureLimitFieldChanged;
        limitCombined.PropertyChanged += OnCaptureLimitFieldChanged;
    }

    private void OnCaptureLimitFieldChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == TextBox.TextProperty && captureLimitsReview is not null) { RetirePresentation(); }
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
        status.Text = $"'{state.Source.Name}' will use these limits at its next refresh: {Describe(desired)}"
            + $"{(state.Saved is null ? " (the defaults)" : string.Empty)}. "
            + $"Its current copy was made with: {Describe(state.Source.Folder.CaptureLimits)}.";
    }

    private async Task ReviewCaptureLimitsAsync(string name, KnowledgeSourceCaptureLimits? proposed, Func<bool> eligible,
        KnowledgeSource? expected = null)
    {
        RetirePresentation();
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
        RetirePresentation();
        status.Text = "Limit change cancelled. Nothing was changed.";
    }

    private static string Describe(KnowledgeSourceCaptureLimits limits) =>
        $"{limits.MaximumFiles} files, {limits.MaximumFileBytes} bytes each, {limits.MaximumCombinedBytes} bytes in total";
}
