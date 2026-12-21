using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("list capabilities", "capabilities.list")]
    [InlineData("Kora, runtime.list", "local.inference")]
    [InlineData("show local runtime status", "NotObserved")]
    [InlineData("show dependency readiness", "kora.storage")]
    [InlineData("describe capability application.get_version", "application.get_version")]
    [InlineData("capabilities.get computer.lock", "unknown-capability")]
    [InlineData("capabilities.get", "invalid-id-input")]
    [InlineData("capabilities.list {\"lane\":\"Execution\"}", "invalid-input")]
    [InlineData("runtime.list foreign", "invalid-input")]
    public async Task Native_read_only_discovery_is_composed_and_does_not_invoke_a_model(string command, string expected)
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.CommandText = command;
        await fixture.ViewModel.RunTypedCommand.ExecuteAsync();
        fixture.ViewModel.ResponseBody.Should().Contain(expected);

        fixture.Session.LockCalls.Should().Be(0);
    }

    [Fact]
    public async Task Registry_version_reads_the_running_version_without_creating_a_durable_version_task()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var records = fixture.HostStore.Records.Count;
        await fixture.RunAsync("Kora, show registry version");
        fixture.ViewModel.ResponseTitle.Should().Be("Kora version");
        fixture.ViewModel.ResponseBody.Should().StartWith("1.2.3").And.Contain("Deployment: Not observed").And.NotContain("{");

        fixture.ViewModel.CommandText = "application.get_version";
        await fixture.ViewModel.RunTypedCommand.ExecuteAsync();
        using var result = System.Text.Json.JsonDocument.Parse(fixture.ViewModel.ResponseBody);
        result.RootElement.GetProperty("version").GetProperty("version").GetString().Should().Be("1.2.3");
        fixture.HostStore.Records.Should().HaveCount(records);
    }

    [Fact]
    public void Native_discovery_rechecks_host_eligibility_before_dispatch()
    {
        var fixture = new Fixture();
        fixture.Session.IsUnlocked = false;
        var run = () => fixture.ViewModel.TryPresentCapabilityCommand("list capabilities");
        run.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public async Task Existing_help_points_to_the_same_canonical_registry_without_changing_selector_actions()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        fixture.ViewModel.CommandText = "help";
        await fixture.ViewModel.RunTypedCommand.ExecuteAsync();
        fixture.ViewModel.ResponseBody.Should().Contain("list capabilities").And.Contain("choose Commands");
        fixture.Catalog.GetCommands().Should().HaveCount(25);
        ReadOnlyCapabilityCatalog.Descriptors.Should().HaveCount(7);
    }

    [Theory]
    [InlineData(false, DependencyReadiness.Missing)]
    [InlineData(false, DependencyReadiness.Ready)]
    [InlineData(true, DependencyReadiness.Missing)]
    [InlineData(true, DependencyReadiness.Ready)]
    public async Task Help_gives_named_examples_and_reference_routes_without_dumping_command_grammar(
        bool localModelsEnabled, DependencyReadiness readiness)
    {
        var fixture = new Fixture();
        fixture.NamePreferences.Name = "Nova";
        fixture.ModelExecutionPreferences.Save(new ModelExecutionSettings(localModelsEnabled, false));
        fixture.Probe.Status = new DependencyStatus(
            "local.inference", "Local model inference (Ollama)", readiness, "Observed readiness.");
        await fixture.ViewModel.InitializeAsync();

        await fixture.RunAsync("Nova, what can you do?");

        fixture.ViewModel.ResponseTitle.Should().Be("Built-in commands are ready.");
        fixture.ViewModel.ResponseBody.Should()
            .Contain("Nova, open settings")
            .And.Contain("Nova, show the queue")
            .And.Contain("Nova, what are you currently working on")
            .And.Contain("Nova, open documentation")
            .And.Contain("choose Commands")
            .And.Contain("session help")
            .And.Contain("list capabilities")
            .And.Contain("For model answers, send a request in a conversation.")
            .And.Contain("An unmatched request outside a conversation is not sent.")
            .And.NotContain("Kora,")
            .And.NotContain("on-device model is ready")
            .And.NotContain(SessionDispositionReviewCommand.Syntax)
            .And.NotContain(SessionQueueCancellationReviewCommand.Syntax)
            .And.NotContain("show spoken summary limits")
            .And.NotContain("set settings.");
        if (localModelsEnabled)
        {
            fixture.ViewModel.ResponseBody.Should().NotContain("On-device models are off");
        }
        else
        {
            fixture.ViewModel.ResponseBody.Should().Contain("On-device models are off; built-in commands remain available.");
        }
        fixture.Session.LockCalls.Should().Be(0);
        fixture.ModelExecutionPreferences.Settings.Should().Be(new ModelExecutionSettings(localModelsEnabled, false));
    }
}
