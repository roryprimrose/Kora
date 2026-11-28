using System.Text.Json;
using AwesomeAssertions;
using Kora.Core.Screen;

namespace Kora.Core.UnitTests.Screen;

public sealed class ScreenCaptureRequestTests
{
    [Fact]
    public void Empty_input_captures_every_monitor_without_Kora_windows() =>
        Read("{}").Should().Be(ScreenCaptureRequest.AllMonitors)
            .And.Be(new ScreenCaptureRequest(ScreenCaptureScope.AllMonitors, null, null, false));

    [Theory]
    [InlineData("""{"target":"all"}""", false)]
    [InlineData("""{"includeKoraWindows":true}""", true)]
    [InlineData("""{"target":"all","includeKoraWindows":false}""", false)]
    public void All_monitor_requests_carry_only_the_inclusion_flag(string json, bool include) =>
        Read(json).Should().Be(new ScreenCaptureRequest(ScreenCaptureScope.AllMonitors, null, null, include));

    [Theory]
    [InlineData("""{"monitor":"2"}""", false)]
    [InlineData("""{"target":"monitor","monitor":"display 2","includeKoraWindows":true}""", true)]
    public void Monitor_scope_is_explicit_or_inferred_from_the_selector(string json, bool include) =>
        Read(json).Should().Be(new ScreenCaptureRequest(ScreenCaptureScope.Monitor, MonitorSelector.ForNumber(2), null, include));

    [Theory]
    [InlineData("""{"window":"  Visual   Studio  "}""", false)]
    [InlineData("""{"target":"window","window":"Visual   Studio","includeKoraWindows":true}""", true)]
    public void Window_scope_is_explicit_or_inferred_and_trimmed(string json, bool include) =>
        Read(json).Should().Be(new ScreenCaptureRequest(ScreenCaptureScope.Window, null, "Visual   Studio", include));

    [Fact]
    public void Window_query_length_is_bounded_inclusively()
    {
        var limit = new string('a', ScreenCaptureRequest.MaximumWindowQueryLength);
        Read($$"""{"window":"{{limit}}"}""")!.Window.Should().Be(limit);
        Read($$"""{"window":"{{limit}}a"}""").Should().BeNull();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("\"all\"")]
    [InlineData("""{"other":1}""")]
    [InlineData("""{"Target":"all"}""")]
    [InlineData("""{"includeKoraWindows":"true"}""")]
    [InlineData("""{"includeKoraWindows":1}""")]
    [InlineData("""{"target":5}""")]
    [InlineData("""{"target":null}""")]
    [InlineData("""{"monitor":2}""")]
    [InlineData("""{"window":["notepad"]}""")]
    [InlineData("""{"target":"desktop"}""")]
    [InlineData("""{"target":"ALL"}""")]
    [InlineData("""{"target":"all","monitor":"1"}""")]
    [InlineData("""{"target":"all","window":"notepad"}""")]
    [InlineData("""{"monitor":"1","window":"notepad"}""")]
    [InlineData("""{"target":"monitor"}""")]
    [InlineData("""{"target":"monitor","monitor":"second"}""")]
    [InlineData("""{"target":"monitor","monitor":"1","window":"notepad"}""")]
    [InlineData("""{"target":"window"}""")]
    [InlineData("""{"target":"window","window":"   "}""")]
    [InlineData("""{"target":"window","window":""}""")]
    [InlineData("""{"target":"window","window":"note\u0007pad"}""")]
    [InlineData("""{"target":"window","window":"note\tpad"}""")]
    [InlineData("""{"target":"window","window":"notepad","monitor":"1"}""")]
    public void Unknown_mistyped_missing_or_conflicting_input_is_rejected(string json) => Read(json).Should().BeNull();

    private static ScreenCaptureRequest? Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        return ScreenCaptureRequest.Read(document.RootElement);
    }
}
