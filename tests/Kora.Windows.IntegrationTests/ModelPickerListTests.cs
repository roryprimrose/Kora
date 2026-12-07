using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Controls;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ModelPickerListTests
{
    private static ProviderCatalogueModel Model(string id, string label) =>
        new(new(id), label, ModelProviderSelection.OllamaCandidate, [new(new("effort"), "Effort", false)], [new(new("window"), "Window", false, 4096)],
            TestModelBindings.For(id));

    [Fact]
    public async Task SharedPickerRendersPinnedAndCollapsedOtherSectionsAndRaisesRowPinAndDetailEvents()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var pinned = new ChatModelRow(ProviderService.Claude, Model("opus", "Opus 5"), "Opus 5", null, "Current", true, true, true, null, true);
            var missing = new ChatModelRow(ProviderService.Claude, null, "retired", "Claude no longer offers this model.", "Unavailable",
                false, false, true, new("retired"), true);
            var other = new ChatModelRow(ProviderService.Claude, Model("sonnet", "Sonnet 5.5"), "Sonnet 5.5", null, "3×", false, true, false, null, true);
            var appDefault = new ChatModelRow(ProviderService.Claude, null, "App default · Sonnet 5.5", null, string.Empty, false, true);
            var group = new ChatModelGroup(ProviderService.Claude, "Claude · Online", null, [appDefault], [pinned, missing], [other], false, new());
            var picker = new ModelPickerList { Groups = new[] { group } };
            var events = new List<(string Kind, ChatModelRow Row)>();
            picker.RowInvoked += (_, args) => events.Add(("row", args.Row));
            picker.PinToggled += (_, args) => events.Add(("pin", args.Row));
            picker.DetailsRequested += (_, args) => events.Add(("details", args.Row));
            var window = new Window { Content = picker, Width = 420, Height = 600 };
            try
            {
                window.Show();
                var expander = picker.GetVisualDescendants().OfType<Expander>().Single();
                (expander.IsVisible, expander.IsExpanded, expander.Header).Should().Be((true, false, (object)"Other models (1)"));
                expander.IsExpanded = true;
                group.OtherExpanded.Should().BeTrue();
                window.UpdateLayout();

                Button RowButton(string label) => picker.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.IsEffectivelyVisible && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), label, StringComparison.Ordinal));
                RowButton("retired, Unavailable, Claude no longer offers this model.").IsEnabled.Should().BeFalse();
                RowButton("Opus 5, Current").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var toggles = picker.GetVisualDescendants().OfType<ToggleButton>().Where(toggle => toggle.IsEffectivelyVisible && toggle.Classes.Contains("icon")).ToArray();
                toggles.Select(toggle => Avalonia.Automation.AutomationProperties.GetName(toggle))
                    .Should().Equal("Unpin Opus 5", "Unpin retired", "Pin Sonnet 5.5");
                toggles[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var details = picker.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.IsEffectivelyVisible && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button),
                        "Effort and context size options", StringComparison.Ordinal)).ToArray();
                details.Should().HaveCount(2);
                details[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                events.Should().Equal(("row", pinned), ("pin", missing), ("details", other));

                picker.ShowDetails = false;
                window.UpdateLayout();
                picker.GetVisualDescendants().OfType<Button>().Count(button => button.IsEffectivelyVisible
                    && string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), "Effort and context size options", StringComparison.Ordinal))
                    .Should().Be(0);
            }
            finally
            {
                window.Close();
            }
        });
    }

    [Fact]
    public async Task DisabledOnlineRowsNameTheirReasonAndOfferNoDetails()
    {
        await HeadlessSession.RunAsync(() =>
        {
            const string Reason = "this session uses on-device models only";
            var status = "Claude can't be used in this session because it uses on-device models only. To use online services, change the AI "
                + "service mode at the top of Settings, Providers, then start a new session.";
            var blocked = new ChatModelRow(ProviderService.Claude, Model("opus", "Opus 5"), "Opus 5", null, "Unavailable", false, false,
                false, null, true, Reason);
            var allowed = new ChatModelRow(ProviderService.Local, Model("qwen", "Qwen"), "Qwen", null, string.Empty, false, true);
            var group = new ChatModelGroup(ProviderService.Claude, "Claude · Online", status,
                [], [], [blocked, allowed], false, new());
            var picker = new ModelPickerList { Groups = new[] { group } };
            var window = new Window { Content = picker, Width = 420, Height = 600 };
            try
            {
                window.Show();
                window.UpdateLayout();
                var shown = picker.GetVisualDescendants().OfType<TextBlock>().Single(text => string.Equals(text.Text, status, StringComparison.Ordinal));
                (shown.TextWrapping, shown.TextTrimming).Should().Be((Avalonia.Media.TextWrapping.Wrap, Avalonia.Media.TextTrimming.None));
                shown.Bounds.Width.Should().BeLessThanOrEqualTo(420);
                shown.Bounds.Height.Should().BeGreaterThan(shown.FontSize * 2, "the whole status wraps onto more lines instead of being cut off");
                var buttons = picker.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).ToArray();

                buttons.Single(button => string.Equals(Avalonia.Automation.AutomationProperties.GetName(button),
                    "Opus 5, Unavailable, " + Reason, StringComparison.Ordinal)).IsEnabled.Should().BeFalse();
                buttons.Single(button => string.Equals(Avalonia.Automation.AutomationProperties.GetName(button), "Qwen", StringComparison.Ordinal))
                    .IsEnabled.Should().BeTrue();
                buttons.Count(button => string.Equals(Avalonia.Automation.AutomationProperties.GetName(button),
                    "Effort and context size options", StringComparison.Ordinal)).Should().Be(1, "only the choosable row offers details");
            }
            finally
            {
                window.Close();
            }
        });
    }
}
