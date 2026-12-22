using Avalonia.Controls;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Controls;
using Kora.Core.Dependencies;
using Kora.Core.Providers;
using Kora.Testing;
using Kora.NativeUxFixture;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class ModelPickerListTests
{
    private static ProviderCatalogueModel Model(string id, string label) =>
        new(new(id), label, ModelProviderSelection.OllamaCandidate, [new(new("effort"), "Effort", false)], [new(new("window"), "Window", false, 4096)],
            TestModelBindings.For(id));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettingsBrowserKeepsIndependentSectionsFlatAccessibleRowsAndPinIdentityAcrossPublication(bool dark)
    {
        await HeadlessSession.RunAsync(() =>
        {
            var sections = new ModelPickerSections();
            var copilot = new ChatModelRow(ProviderService.Copilot, Model("sonnet", "Sonnet"), "Sonnet",
                "A full provider notice that wraps at narrow widths. This additional model detail must remain readable without clipping or horizontal overflow.",
                "GitHub Copilot", false, true, CanPin: true);
            var direct = new ChatModelRow(ProviderService.Claude, Model("sonnet", "Sonnet"), "Sonnet", null,
                "Claude", false, true, CanPin: true);
            var unavailable = new ChatModelRow(ProviderService.Codex, null, "Old model", null, "Codex · Unavailable", false, false,
                true, new("old"), true, "Not supported in Kora yet. Choose another service.");
            ChatModelGroup Group(ProviderService service, params ChatModelRow[] rows) =>
                new(service, service.ToString(), null, [], [], rows, false, sections, settings: true);
            var picker = new ModelPickerList
            {
                SettingsPresentation = true, ShowDetails = false,
                Groups = new[] { Group(ProviderService.Copilot, copilot), Group(ProviderService.Claude, direct), Group(ProviderService.Codex, unavailable) },
            };
            var search = new TextBox();
            var window = new Window
            {
                Width = 360, Height = 700, RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light,
                Content = new StackPanel { Children = { search, picker } },
            };
            var presentation = new Avalonia.Application();
            NativeUxFixtureHost.LoadPresentation(presentation);
            var resources = presentation.Resources;
            presentation.Resources = new ResourceDictionary();
            window.Resources = resources;
            var styles = presentation.Styles.ToArray();
            presentation.Styles.Clear();
            foreach (var style in styles) { window.Styles.Add(style); }
            var events = new List<(string Kind, ProviderService Service)>();
            picker.RowInvoked += (_, args) => events.Add(("row", args.Row.Service));
            picker.PinToggled += (_, args) => events.Add(("pin", args.Row.Service));
            try
            {
                window.Show();
                void Render() { window.UpdateLayout(); using (window.CaptureRenderedFrame()) { } }
                Render();
                var expanders = picker.GetVisualDescendants().OfType<Expander>().Where(item => item.IsEffectivelyVisible).ToArray();
                expanders.Should().HaveCount(3);
                expanders.Should().OnlyContain(item => item.IsExpanded);
                var first = expanders.Single(item => item.DataContext is ChatModelGroup { Service: ProviderService.Copilot });
                first.IsExpanded = false;
                Render();
                expanders.Single(item => item.DataContext is ChatModelGroup { Service: ProviderService.Claude }).IsExpanded.Should().BeTrue();
                first.IsExpanded = true;
                Render();

                Button Row(ProviderService service) => picker.GetVisualDescendants().OfType<Button>().Single(button =>
                    button.IsEffectivelyVisible && button.Classes.Contains("model-row")
                    && button.DataContext is ChatModelRow row && row.Service == service);
                ToggleButton Pin(ProviderService service) => picker.GetVisualDescendants().OfType<ToggleButton>().Single(button =>
                    button.IsEffectivelyVisible && button.Classes.Contains("model-pin")
                    && button.DataContext is ChatModelRow row && row.Service == service);
                var rowButton = Row(ProviderService.Copilot);
                search.Focus();
                Render();
                rowButton.BorderThickness.Should().Be(new Thickness(0));
                ((ISolidColorBrush)rowButton.Background!).Color.A.Should().Be(0);
                var pin = Pin(ProviderService.Copilot);
                pin.Bounds.Width.Should().BeGreaterThanOrEqualTo(24);
                pin.Bounds.Height.Should().BeGreaterThanOrEqualTo(24);
                pin.BorderThickness.Should().Be(new Thickness(0));
                AutomationProperties.GetName(pin).Should().Be("Pin Sonnet");
                var notice = rowButton.GetVisualDescendants().OfType<TextBlock>().Single(text => string.Equals(text.Text, copilot.Notice, StringComparison.Ordinal));
                notice.TextWrapping.Should().Be(TextWrapping.Wrap);
                notice.Bounds.Height.Should().BeGreaterThan(notice.FontSize * 2);
                Row(ProviderService.Codex).IsEffectivelyEnabled.Should().BeFalse();
                Row(ProviderService.Codex).Focus().Should().BeFalse();
                var disabledPoint = Row(ProviderService.Codex).TranslatePoint(new Point(8, 8), window)!.Value;
                window.MouseDown(disabledPoint, MouseButton.Left);
                window.MouseUp(disabledPoint, MouseButton.Left);
                events.Should().BeEmpty();

                pin.Focus().Should().BeTrue();
                window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
                events.Should().Equal(("pin", ProviderService.Copilot));
                picker.Groups = new[]
                {
                    new ChatModelGroup(ProviderService.Unset, "Pinned", null, [], [], [copilot with { IsPinned = true }], false, sections, settings: true),
                    Group(ProviderService.Copilot), Group(ProviderService.Claude, direct), Group(ProviderService.Codex, unavailable),
                };
                Dispatcher.UIThread.RunJobs();
                Render();
                Pin(ProviderService.Copilot).IsFocused.Should().BeTrue("the same keyed pin keeps keyboard focus when moved to global Pinned");
                AutomationProperties.GetName(Pin(ProviderService.Copilot)).Should().Be("Unpin Sonnet");
                var directRow = Row(ProviderService.Claude);
                picker.Groups = new[]
                {
                    new ChatModelGroup(ProviderService.Unset, "Pinned", null, [], [], [copilot with { IsPinned = true }], false, sections, settings: true),
                    Group(ProviderService.Copilot), Group(ProviderService.Claude, direct), Group(ProviderService.Codex, unavailable),
                };
                Render();
                Row(ProviderService.Claude).Should().BeSameAs(directRow, "unchanged keyed rows survive publication");
                Row(ProviderService.Claude).Focus();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                events.Should().Equal(("pin", ProviderService.Copilot), ("row", ProviderService.Claude));
            }
            finally { window.Close(); }
        });
    }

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
                var expander = picker.GetVisualDescendants().OfType<Expander>().Single(item => item.IsEffectivelyVisible);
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
    public async Task AccountLinkNamesTheServiceAndDoesNotInvokeAModelOrARetiredGroup()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var group = new ChatModelGroup(ProviderService.Claude, "Claude · Online", "Kora can't use the saved sign-in.",
                [], [], [], false, new()) { Recovery = ChatModelGroup.RecoveryAction.SignInAgain };
            var picker = new ModelPickerList { Groups = new[] { group } };
            var requests = new List<ChatModelGroup>();
            picker.RecoveryRequested += (_, target) => requests.Add(target);
            picker.RowInvoked += (_, _) => throw new InvalidOperationException("Recovery cannot select a model.");
            var window = new Window { Content = picker, Width = 400, Height = 300 };
            try
            {
                window.Show();
                window.UpdateLayout();
                var link = picker.GetVisualDescendants().OfType<Button>()
                    .Single(button => button.IsEffectivelyVisible && button.Content is "Sign in again");
                AutomationProperties.GetName(link).Should().Be("Sign in again · Claude");
                link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                picker.Groups = Array.Empty<ChatModelGroup>();
                link.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                requests.Should().ContainSingle().Which.Should().BeSameAs(group);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public async Task DisabledOnlineRowsNameTheirReasonAndOfferNoDetails()
    {
        await HeadlessSession.RunAsync(() =>
        {
            const string Reason = "this session uses on-device models only";
            var status = "Claude can't be used in this session because it uses on-device models only. To use online services, change the AI "
                + "service mode in Settings, Models, then start a new session.";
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
