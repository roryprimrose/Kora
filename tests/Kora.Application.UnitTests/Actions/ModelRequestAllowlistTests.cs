using AwesomeAssertions;
using Kora.Application.Catalogues;
using Kora.Application.Configuration;
using Kora.Application.UnitTests.Tools;
using Kora.Core.Actions;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Mcp;
using Kora.Core.Tools;

namespace Kora.Application.UnitTests.Catalogues;

public sealed class ModelRequestAllowlistTests
{
    [Fact]
    public void Shared_tool_server_and_category_choices_withdraw_and_restore_the_same_binding()
    {
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request);
        var store = new KoraMcpServerTests.MemoryStore();
        var directories = new LocalArtifactDirectoryPreferences(store);
        var configuration = new ArtifactDirectoryConfigurationService(directories, new AuditLog());
        var preferences = new McpCapabilityPreferences(new ArtifactUsePreferences(store), directories, configuration);
        var binding = new ModelRequestAllowlist.Binding(SettingsNavigationTool.Id, "presentation.find");
        var allowlist = new ModelRequestAllowlist([binding]);
        allowlist.Admitted(preferences).Should().Equal(binding);
        preferences.SetToolEnabled(KoraMcpCatalog.ServerId, binding.ToolId, false);
        allowlist.Admitted(preferences).Should().BeEmpty();
        allowlist.AllowsTool(binding.ToolId, preferences).Should().BeFalse();
        preferences.SetToolEnabled(KoraMcpCatalog.ServerId, binding.ToolId, true);
        allowlist.Admitted(preferences).Should().Equal(binding);
        preferences.SetServerEnabled(KoraMcpCatalog.ServerId, false);
        allowlist.Admitted(preferences).Should().BeEmpty();
        preferences.SetServerEnabled(KoraMcpCatalog.ServerId, true);
        preferences.SetCategoryEnabled(KoraMcpCatalog.ServerId, McpCapabilityCategory.Tools, false);
        allowlist.Admitted(preferences).Should().BeEmpty();
        preferences.SetCategoryEnabled(KoraMcpCatalog.ServerId, McpCapabilityCategory.Tools, true);
        allowlist.Admitted(preferences).Should().Equal(binding);
        ModelRequestAllowlist.Default.Admitted(preferences).Should().Equal(
            new ModelRequestAllowlist.Binding(SurfaceVisibilityTool.Id, SurfaceVisibilityTool.Id));
        preferences.SetToolEnabled(KoraMcpCatalog.ServerId, SurfaceVisibilityTool.Id, false);
        ModelRequestAllowlist.Default.Admitted(preferences).Should().BeEmpty();
        ModelRequestAllowlist.Default.AllowsTool(SurfaceVisibilityTool.Id, preferences).Should().BeFalse();
        preferences.SetToolEnabled(KoraMcpCatalog.ServerId, SurfaceVisibilityTool.Id, true);
        foreach (var id in KoraMcpCatalog.ToolIds)
        { ModelRequestAllowlist.Default.AllowsTool(id, preferences).Should().BeTrue(); }
    }

    [Theory]
    [InlineData("unknown.tool", "presentation.find")]
    [InlineData(MaintenanceTools.Check, "presentation.find")]
    [InlineData("settings.view", "questions.answer")]
    [InlineData("settings.view", "future.unknown")]
    [InlineData("settings.view", "presentation.navigate")]
    public void Invalid_host_only_or_pending_bindings_throw(string toolId, string actionId)
    {
        var create = () => new ModelRequestAllowlist([new(toolId, actionId)]);
        create.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Missing_collection_and_duplicate_tool_bindings_are_rejected()
    {
        var missing = () => new ModelRequestAllowlist(null!);
        missing.Should().Throw<ArgumentNullException>();
        var duplicates = () => new ModelRequestAllowlist(
            [new(SettingsNavigationTool.Id, "presentation.find"), new(SettingsNavigationTool.Id, "presentation.find")]);
        duplicates.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Resolver_cannot_substitute_another_descriptor_identity()
    {
        var descriptor = new ActionDescriptor("presentation.find", ActionDescriptor.Target.FocusedSurface,
            ActionLanes.UserClick, ActionRiskClass.NavigationOrStop, "host", "parser", []);
        var create = () => new ModelRequestAllowlist(
            [new(SettingsNavigationTool.Id, "settings.propose_change")], _ => descriptor);
        create.Should().Throw<ArgumentException>();
    }

    private sealed class AuditLog : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
