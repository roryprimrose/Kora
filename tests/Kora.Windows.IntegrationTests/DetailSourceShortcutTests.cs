using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Core.Hosting;
using Kora.Core.Presentation;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class DetailSourceShortcutTests
{
    [Theory]
    [InlineData(DetailContentKind.PlainText, "A needle in plain text.", false)]
    [InlineData(DetailContentKind.Markdown, "```mermaid\ngraph TD; needle-->B\n```", false)]
    [InlineData(DetailContentKind.Markdown, "# Title\n\nA needle paragraph.", true)]
    public Task CtrlUTogglesSourceOnlyWhereMessageDetailsShowTheSwitch(DetailContentKind kind, string source, bool twoViews) =>
        HeadlessSession.RunAsync(() =>
    {
        var request = HostRequest.Create(RequestOrigin.LocalUi);
        var content = new AdmittedDetailContent(new(new(Guid.NewGuid()), 1), kind, DetailContentOrigin.FinalizedResponse,
            DetailSensitivity.DisclosureConfirmationRequired, "Message details", "Exact source", source,
            new(request.SessionId, request.RequestId, request.TaskId));
        var state = new DetailViewerState(content, () => true);
        var result = new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance).Render(source, content.Kind);
        state.CompleteRender(state.Generation, result.SemanticText, result.Status, result.IsFallback).Should().BeTrue();
        var window = new DetailWindow(state, result, (_, _, _, _) => Task.CompletedTask) { Width = 640, Height = 500 };
        window.Show();
        try
        {
            var toggle = window.FindControl<CheckBox>("SourceToggle")!;
            toggle.IsVisible.Should().Be(twoViews, "only two-view message details offer the source switch");
            var search = window.FindControl<TextBox>("SearchInput")!;
            search.Text = "needle";
            window.FindControl<Button>("FirstMatch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
            state.MatchCount.Should().Be(1);
            var reader = window.FindControl<TextBox>("ContentReader")!;
            var match = (state.MatchStart, state.MatchLength, reader.SelectionStart, reader.SelectionEnd);
            search.Focus().Should().BeTrue();

            window.KeyPress(Key.U, RawInputModifiers.Control, PhysicalKey.U, null);
            window.KeyRelease(Key.U, RawInputModifiers.Control, PhysicalKey.U, null);
            window.UpdateLayout();

            toggle.IsChecked.Should().Be(twoViews);
            state.IsSource.Should().Be(twoViews);
            if (!twoViews)
            {
                state.MatchCount.Should().Be(1, "a hidden switch cannot clear the active Find");
                (state.MatchStart, state.MatchLength, reader.SelectionStart, reader.SelectionEnd).Should().Be(match,
                    "a hidden switch cannot clear the selection");
            }
        }
        finally { window.ClearAndClose(); }
    });
}
