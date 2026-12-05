using AwesomeAssertions;
using Kora.Core.Screen;
using Kora.Core.Tools;
using Kora.Tools.Screen;
using static Kora.Tools.UnitTests.Screen.FakeScreenCaptureSource;

namespace Kora.Tools.UnitTests.Screen;

public sealed class ScreenCaptureTests
{
    private static readonly DisplayMonitor[] Row = [Monitor(3, 3840), Monitor(1, 0), Monitor(2, 1920, primary: true)];

    [Fact]
    public async Task All_monitors_are_captured_in_display_order_with_descriptive_labels()
    {
        var source = new FakeScreenCaptureSource { Monitors = Row };
        var request = new ScreenCaptureRequest(ScreenCaptureScope.AllMonitors, null, null, IncludeKoraWindows: true);

        var reply = await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken);

        reply.Outcome.Should().Be(CapabilityOutcome.Succeeded);
        reply.Reason.Should().Be(ScreenTools.CaptureReason);
        reply.Screen!.Capture!.Target.Should().Be(ScreenCapture.AllMonitorsTarget);
        reply.Images.Select(image => image.Label).Should().Equal(
            "Display 1 (left)", "Display 2 (primary, middle)", "Display 3 (right)");
        source.MonitorCaptures.Select(capture => (capture.Monitor.Number, capture.IncludeKoraWindows))
            .Should().Equal((1, true), (2, true), (3, true));
        source.WindowCaptures.Should().BeEmpty();
        ShouldMatch(reply, request);
    }

    [Fact]
    public async Task All_monitor_capture_is_bounded_to_the_host_image_limit()
    {
        var source = new FakeScreenCaptureSource
        {
            Monitors = [.. Enumerable.Range(1, 10).Reverse().Select(number => Monitor(number, number * 1920))],
        };

        var reply = await new ScreenCapture(source).ExecuteAsync(ScreenCaptureRequest.AllMonitors, TestContext.Current.CancellationToken);

        reply.Images.Should().HaveCount(ScreenImageBounds.MaximumImagesPerCapture);
        source.MonitorCaptures.Select(capture => capture.Monitor.Number).Should().Equal(1, 2, 3, 4, 5, 6, 7, 8);
        source.MonitorCaptures.Should().OnlyContain(capture => !capture.IncludeKoraWindows);
        ShouldMatch(reply, ScreenCaptureRequest.AllMonitors);
    }

    [Theory]
    [InlineData("2", 2, "Display 2 (primary, middle)")]
    [InlineData("primary", 2, "Display 2 (primary, middle)")]
    [InlineData("left", 1, "Display 1 (left)")]
    [InlineData("display 3", 3, "Display 3 (right)")]
    public async Task One_selected_monitor_is_captured_and_named_as_the_target(string selector, int number, string label)
    {
        var source = new FakeScreenCaptureSource { Monitors = Row };
        var request = new ScreenCaptureRequest(ScreenCaptureScope.Monitor, MonitorSelector.Parse(selector), null, false);

        var reply = await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken);

        reply.Screen!.Capture!.Target.Should().Be(label);
        reply.Images.Should().ContainSingle().Which.Label.Should().Be(label);
        source.MonitorCaptures.Should().ContainSingle().Which.Should().Be((Row.Single(item => item.Number == number), label, false));
        ShouldMatch(reply, request);
    }

    [Theory]
    [InlineData("4", ScreenCapture.MonitorNotFoundReason)]
    [InlineData("top", ScreenCapture.MonitorAmbiguousReason)]
    public async Task Unresolved_monitor_selection_is_unavailable_without_capturing(string selector, string reason)
    {
        var source = new FakeScreenCaptureSource { Monitors = Row };
        var request = new ScreenCaptureRequest(ScreenCaptureScope.Monitor, MonitorSelector.Parse(selector), null, false);

        var reply = await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken);

        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, reason));
        reply.Images.Should().BeEmpty();
        source.MonitorCaptures.Should().BeEmpty();
    }

    [Fact]
    public async Task Best_matching_window_is_captured_with_an_application_and_title_label()
    {
        var source = new FakeScreenCaptureSource
        {
            Windows = [Window("Mail", "Inbox", 0), Window("Notepad", "b.txt - Notepad", 3), Window("Notepad", "a.txt - Notepad", 2)],
        };
        var request = new ScreenCaptureRequest(ScreenCaptureScope.Window, null, "notepad", false);

        var reply = await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken);

        reply.Screen!.Capture!.Target.Should().Be(ScreenCapture.WindowTarget);
        reply.Images.Should().ContainSingle().Which.Label.Should().Be("Window: Notepad - a.txt - Notepad");
        source.WindowCaptures.Should().ContainSingle().Which.Window.ZOrder.Should().Be(2);
        source.MonitorCaptures.Should().BeEmpty();
        ShouldMatch(reply, request);
    }

    [Fact]
    public async Task Window_labels_are_printable_and_bounded_without_splitting_characters()
    {
        var title = "Line\u0001break " + new string('x', 133) + "\U0001F600tail";
        var source = new FakeScreenCaptureSource { Windows = [Window("Edge", title, 0)] };
        var request = new ScreenCaptureRequest(ScreenCaptureScope.Window, null, "edge", false);

        var reply = await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken);

        var label = reply.Images.Single().Label;
        label.Should().StartWith("Window: Edge - Line break xxx").And.HaveLength(CapturedScreenImage.MaximumLabelLength - 1);
        label.Should().NotContain("\U0001F600").And.NotContain("\ud83d");
        ShouldMatch(reply, request);
    }

    [Fact]
    public async Task Kora_windows_are_excluded_unless_the_request_includes_them()
    {
        var source = new FakeScreenCaptureSource { Windows = [Window("Kora", "Kora", 0, isKora: true)] };
        var excluded = new ScreenCaptureRequest(ScreenCaptureScope.Window, null, "kora", false);

        (await new ScreenCapture(source).ExecuteAsync(excluded, TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, ScreenCapture.WindowNotFoundReason));
        source.WindowCaptures.Should().BeEmpty();

        var included = excluded with { IncludeKoraWindows = true };
        var reply = await new ScreenCapture(source).ExecuteAsync(included, TestContext.Current.CancellationToken);
        reply.Images.Single().Label.Should().Be("Window: Kora - Kora");
        ShouldMatch(reply, included);
    }

    [Theory]
    [InlineData(ScreenCaptureScope.AllMonitors)]
    [InlineData(ScreenCaptureScope.Monitor)]
    public async Task No_monitors_is_unavailable(ScreenCaptureScope scope)
    {
        var source = new FakeScreenCaptureSource();
        var request = new ScreenCaptureRequest(scope, scope == ScreenCaptureScope.Monitor ? MonitorSelector.ForNumber(1) : null, null, false);

        (await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken))
            .Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "no-monitors"));
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("null")]
    [InlineData("duplicate")]
    [InlineData("monitors-failure")]
    [InlineData("capture-failure")]
    [InlineData("windows-failure")]
    [InlineData("window-capture-failure")]
    [InlineData("disposed")]
    public async Task Native_failures_and_malformed_monitor_inventory_are_unavailable(string fault)
    {
        var source = new FakeScreenCaptureSource { Monitors = Row, Windows = [Window("Notepad", "notes", 0)] };
        var request = ScreenCaptureRequest.AllMonitors;
        switch (fault)
        {
            case "invalid": source.Monitors = [Row[0], Row[1] with { ScalePercent = 0 }]; break;
            case "null": source.Monitors = [Row[0], null!]; break;
            case "duplicate": source.Monitors = [Row[0], Row[1] with { Number = 3 }]; break;
            case "monitors-failure": source.MonitorsFailure = new InvalidOperationException("native"); break;
            case "capture-failure": source.CaptureFailure = new InvalidOperationException("native"); break;
            case "windows-failure":
                source.WindowsFailure = new InvalidOperationException("native");
                request = new(ScreenCaptureScope.Window, null, "notepad", false);
                break;
            case "window-capture-failure":
                source.CaptureFailure = new InvalidOperationException("native");
                request = new(ScreenCaptureScope.Window, null, "notepad", false);
                break;
            default: source.MonitorsFailure = new ObjectDisposedException("native"); break;
        }

        var reply = await new ScreenCapture(source).ExecuteAsync(request, TestContext.Current.CancellationToken);

        reply.Should().Be(new CapabilityReply(CapabilityOutcome.Unavailable, "screen-capture-unavailable"));
        reply.Images.Should().BeEmpty();
        source.MonitorCaptures.Should().BeEmpty();
        source.WindowCaptures.Should().BeEmpty();
    }

    [Fact]
    public async Task Cancellation_and_unexpected_failures_propagate()
    {
        var source = new FakeScreenCaptureSource { Monitors = Row, Windows = [Window("Notepad", "notes", 0)] };
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var capture = new ScreenCapture(source);

        await FluentActions.Awaiting(() => capture.ExecuteAsync(ScreenCaptureRequest.AllMonitors, cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => capture.ExecuteAsync(new(ScreenCaptureScope.Window, null, "notepad", false), cancelled.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        source.CaptureFailure = new OperationCanceledException();
        await FluentActions.Awaiting(() => capture.ExecuteAsync(ScreenCaptureRequest.AllMonitors, CancellationToken.None))
            .Should().ThrowAsync<OperationCanceledException>();
        source.CaptureFailure = new InvalidDataException("bad png");
        await FluentActions.Awaiting(() => capture.ExecuteAsync(ScreenCaptureRequest.AllMonitors, CancellationToken.None))
            .Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Malformed_requests_are_rejected()
    {
        var capture = new ScreenCapture(new FakeScreenCaptureSource { Monitors = Row });

        await FluentActions.Awaiting(() => capture.ExecuteAsync(null!, CancellationToken.None))
            .Should().ThrowAsync<ArgumentNullException>();
        await FluentActions.Awaiting(() => capture.ExecuteAsync(new(ScreenCaptureScope.Monitor, null, null, false), CancellationToken.None))
            .Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => capture.ExecuteAsync(new(ScreenCaptureScope.Window, null, null, false), CancellationToken.None))
            .Should().ThrowAsync<ArgumentException>();
    }

    private static void ShouldMatch(CapabilityReply reply, ScreenCaptureRequest request)
    {
        ScreenTools.Matches(reply, ScreenTools.Capture, new(null, ScreenCapture: request)).Should().BeTrue();
        CapabilityReplyWire.IsWithinLimit(reply).Should().BeTrue();
    }
}
