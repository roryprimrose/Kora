using System.Xml.Linq;
using AwesomeAssertions;

namespace Kora.Windows.IntegrationTests;

public sealed class AuditRetentionUiContractTests
{
    [Fact]
    public void Native_field_applies_and_previews_inline_with_shared_registry_lifetime_and_bootstrap_before_audit_writes()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        var root = directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
        var controls = XDocument.Load(Path.Combine(root, "src", "Kora", "SettingsView.axaml")).Descendants().ToArray();
        var selector = controls.Single(control =>
            string.Equals(control.Attribute("Value")?.Value, "{Binding SelectedAuditRetentionDays}", StringComparison.Ordinal));
        selector.Name.LocalName.Should().Be("SettingsNumberField");
        selector.Attribute("Minimum")!.Value.Should().Be("{x:Static configuration:AuditRetentionDays.Minimum}");
        selector.Attribute("Maximum")!.Value.Should().Be("{x:Static configuration:AuditRetentionDays.Maximum}");
        selector.Attribute("SavedValue")!.Value.Should().Be("{Binding SavedAuditRetentionDays}");
        selector.Attribute("ApplyCommand")!.Value.Should().Be("{Binding SaveAuditRetentionCommand}");
        selector.Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeAuditRetentionNative}");
        foreach (var command in new[] { "ResetAuditRetentionCommand", "RefreshAuditRetentionCommand" })
        {
            controls.Single(control => string.Equals(control.Attribute("Command")?.Value, "{Binding " + command + "}", StringComparison.Ordinal))
                .Attribute("IsEnabled")!.Value.Should().Be("{Binding CanChangeAuditRetentionNative}");
        }
        controls.SelectMany(control => control.Attributes()).Should().NotContain(attribute =>
            attribute.Value.Contains("ProposedAuditImpactDays", StringComparison.Ordinal)
            || attribute.Value.Contains("PreviewAuditImpactCommand", StringComparison.Ordinal));
        controls.Single(control =>
            string.Equals(control.Attribute("Text")?.Value, "{Binding AuditImpactPreviewStatus}", StringComparison.Ordinal))
            .Attribute("AutomationProperties.Name")!.Value.Should().Be("Read-only audit impact preview status");
        File.ReadAllText(Path.Combine(root, "src", "Kora", "SettingsWindowController.cs"))
            .Should().Contain("BindAuditRetentionNativeLifetime").And.Contain("Volatile.Read(ref nativeVisibilityRevision) == revision");
        var composition = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        composition.Should().Contain("new WindowsSqliteHostInteractionStore(paths, tasks, auditPolicy: auditPolicy, sessionRetentionPolicy: sessionPolicy)")
            .And.Contain("diagnosticPolicy: diagnosticPolicy, auditPolicy: auditPolicy")
            .And.Contain("services.AddSingleton(auditPolicy)")
            .And.Contain("services.AddSingleton<IAuditRetentionSessionStore>(interactions)")
            .And.Contain("services.AddSingleton<AuditRetentionConfigurationService>()")
            .And.Contain("throw new AuditRetentionUnavailableException(exception)")
            .And.Contain("Inspect device-local audit preference and required audit/intent receipts")
            .And.Contain("no fallback policy or automatic replay");
        composition.IndexOf("auditConfiguration.Observe()", StringComparison.Ordinal)
            .Should().BeLessThan(composition.IndexOf(".RecoverAsync(CancellationToken.None)", StringComparison.Ordinal));
        composition.IndexOf("new LocalSessionRetentionPreferences(paths).Load()", StringComparison.Ordinal)
            .Should().BeGreaterThan(0)
            .And.BeLessThan(composition.IndexOf("interactions.InitializeAsync(", StringComparison.Ordinal));
    }

    [Fact]
    public void Startup_retention_runs_after_recovery_and_the_shown_window_and_is_joined_at_shutdown()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, ".github", "copilot-instructions.md")))
        {
            directory = directory.Parent;
        }
        var root = directory?.FullName ?? throw new InvalidOperationException("Source root unavailable.");
        var composition = File.ReadAllText(Path.Combine(root, "src", "Kora", "Program.cs"));
        var app = File.ReadAllText(Path.Combine(root, "src", "Kora", "App.axaml.cs"));

        composition.IndexOf("App.StartupRetention = CreateStartupRetention(", StringComparison.Ordinal)
            .Should().BeGreaterThan(composition.IndexOf(".RecoverAsync(CancellationToken.None)", StringComparison.Ordinal));
        composition.Should().NotContain(".RunAsync(CancellationToken.None).AsTask()).GetAwaiter().GetResult()",
                "diagnostic retention must not block startup before the window is shown")
            .And.NotContain("PruneAuditPrefixAsync(() => auditConfiguration.IsCurrentObservation(auditObservation), CancellationToken.None)",
                "audit retention must not block startup before the window is shown")
            .And.Contain("await startupRetention.DisposeAsync()");
        var post = app.IndexOf("Dispatcher.UIThread.Post(static () =>", StringComparison.Ordinal);
        var start = app.IndexOf("StartupRetention?.Start();", post, StringComparison.Ordinal);
        post.Should().BeGreaterThan(-1);
        start.Should().BeGreaterThan(post);
        app.IndexOf("Avalonia.Threading.DispatcherPriority.Background);", start, StringComparison.Ordinal)
            .Should().BeGreaterThan(start, "startup retention starts in the background-priority post after the shown windows render");
    }
}
