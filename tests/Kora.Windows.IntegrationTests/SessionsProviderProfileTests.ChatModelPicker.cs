using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class SessionsProviderProfileTests
{
    [Theory]
    [InlineData("composer")]
    [InlineData("session")]
    [InlineData("control")]
    [InlineData("failed-read")]
    public async Task Submit_does_not_use_a_retired_or_failed_model_observation(string boundary)
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        var other = await workspace.CreateAsync(new("Other session"), Kora.Core.Hosting.RequestOrigin.LocalUi, f.Token);
        await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
        var prefs = new LocalProviderProfilePreferences(f.Paths);
        prefs.Save(new(ProviderService.Unset, []));
        var catalogue = new PausedChatCatalogue(f.Time);
        var app = new ProviderProfileConfigurationService(prefs, catalogue, admission, new Audit(), f.Time);
        var profiles = new SessionProviderProfileConfigurationService(workspace, f.Store, prefs, catalogue, f.Time,
            NullLogger<SessionProviderProfileConfigurationService>.Instance, app);
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, providers: profiles);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single(entry => entry.Authority.SessionId == f.Request.SessionId));
        viewer.ComposerBody = "original message";
        var sending = viewer.SubmitConversationAsync(Kora.Core.Conversation.PromptSubmissionMode.Queue);
        await catalogue.Entered.Task.WaitAsync(f.Token);
        try
        {
            if (boundary is "composer") { viewer.ComposerBody = "replacement message"; }
            if (boundary is "session") { await viewer.SelectAsync(viewer.Sessions.Single(entry => entry.Authority == other.Authority)); }
            if (boundary is "control") { access.ControlRevision++; }
        }
        finally
        {
            if (boundary is "failed-read") { catalogue.Release.SetException(new IOException("Synthetic catalogue failure")); }
            else { catalogue.Release.SetResult(); }
        }
        await sending.WaitAsync(f.Token);
        viewer.ConversationStatusFeedback.Should().BeNull();
        viewer.ConversationMessages.Should().BeEmpty();
        if (boundary is "composer") { viewer.ComposerBody.Should().Be("replacement message"); }
        if (boundary is "failed-read")
        {
            viewer.ComposerBody.Should().Be("original message");
            viewer.ConversationStatus.Should().StartWith("Your model settings couldn't be checked.");
            viewer.ConversationStatus.Should().NotContain("No AI model is on");
        }
        viewer.Close();
    }

    private sealed class PausedChatCatalogue(TimeProvider time) : IProviderCapabilityCatalogue
    {
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<ProviderCatalogueObservation> ObserveAsync(CancellationToken cancellationToken)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return await new Catalogue(time).ObserveAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task ComposerChipAppliesNativePicksDirectlyWithoutSubstitutingOptionsAndRefusesUnavailableSends()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var session = f.Request.SessionId;
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
        var prefs = new LocalProviderProfilePreferences(f.Paths);
        prefs.Save(new(ProviderService.Unset,
            [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
        var appBytes = prefs.Load()!.Serialize();
        var services = new ServiceCollection();
        services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
        services.AddSingleton(f.Store);
        services.AddSingleton(workspace);
        services.AddSingleton(admission);
        services.AddSingleton<ISecurityAuditLog>(new Audit());
        services.AddSingleton<TimeProvider>(f.Time);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
            NullLogger<SessionProviderProfileConfigurationService>.Instance);
        ProviderProfileComposition.Configure(services);
        services.AddSingleton<IProviderCapabilityCatalogue>(new Catalogue(f.Time));
        await using var provider = services.BuildServiceProvider();
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single(entry => entry.Authority.SessionId == session));

        viewer.ComposerBody = "Keep this message";
        await viewer.SubmitConversationAsync(Kora.Core.Conversation.PromptSubmissionMode.Queue);
        viewer.ConversationStatus.Should().Be("No AI model is on or available for this session, so I couldn't answer your message. "
            + "Open Settings > Models to turn one on or check its setup. Your message is still here.");
        viewer.ComposerBody.Should().Be("Keep this message");
        viewer.ConversationStatusFeedback.Should().NotBeNull();
        var feedback = viewer.ConversationStatusFeedback!;
        feedback.IsCurrent.Should().BeTrue();
        feedback.Actions.Should().ContainSingle().Which.Should().Be(new Kora.Application.ViewModels.ResponseAction(
            Kora.Application.ViewModels.ResponseActionKind.OpenSettings, "Open Settings > Models", "settings.models"));
        viewer.ComposerBody = "Changed message";
        feedback.IsCurrent.Should().BeFalse();

        await viewer.OpenChatModelsAsync();
        var local = viewer.ChatModelGroups.Single(group => group.Service == ProviderService.Local);
        await viewer.ApplyChatModelAsync(local.Rows.Single(row => row.Model is null));
        var serviceOnly = await f.Store.ReadProviderProfile(session, f.Token);
        serviceOnly.Desired.Service.Should().Be(ProviderService.Local);
        serviceOnly.Desired.Binding.Should().BeNull();
        viewer.ModelChipLabel.Should().Be("On-device · Synthetic original model · Synthetic effort");

        await viewer.OpenChatModelsAsync();
        await viewer.ApplyChatModelAsync(viewer.ChatModelGroups.Single(group => group.Service == ProviderService.Local)
            .Rows.Single(row => string.Equals(row.Model?.Id.Value, "model-next", StringComparison.Ordinal)));
        var picked = await f.Store.ReadProviderProfile(session, f.Token);
        picked.Revision.Should().Be(serviceOnly.Revision + 1);
        (picked.Desired.Model?.Value, picked.Desired.Reasoning?.Value, picked.Desired.Context?.Value)
            .Should().Be(("model-next", "effort", "window"));
        viewer.ModelChipLabel.Should().Be("On-device · Synthetic next model · Synthetic effort");
        viewer.ChatModelStatus.Should().BeNull();

        await viewer.OpenChatModelsAsync();
        await viewer.ApplyChatModelAsync(viewer.ChatModelGroups.Single(group => group.Service == ProviderService.Claude).Rows.Single());
        viewer.ChatModelStatus.Should().Be("That choice isn't available because Claude isn't available to me yet. Choose another service.");
        (await f.Store.ReadProviderProfile(session, f.Token)).Revision.Should().Be(picked.Revision);
        prefs.Load()!.Serialize().Should().Be(appBytes);
    }

    [Fact]
    public async Task ComposerPinsPersistDeviceLocallyAndAnUnofferedPinIsNeverPicked()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var session = f.Request.SessionId;
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
        new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local,
            [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
        var services = new ServiceCollection();
        services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
        services.AddSingleton(f.Store);
        services.AddSingleton(workspace);
        services.AddSingleton(admission);
        services.AddSingleton<ISecurityAuditLog>(new Audit());
        services.AddSingleton<TimeProvider>(f.Time);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
            NullLogger<SessionProviderProfileConfigurationService>.Instance);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<PinnedModelService>>(NullLogger<PinnedModelService>.Instance);
        ProviderProfileComposition.Configure(services);
        services.AddSingleton<IProviderCapabilityCatalogue>(new Catalogue(f.Time));
        await using var provider = services.BuildServiceProvider();
        var pins = provider.GetRequiredService<PinnedModelService>();
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
        viewer.BindPinnedModels(pins);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single(entry => entry.Authority.SessionId == session));
        await viewer.OpenChatModelsAsync();
        var before = await f.Store.ReadProviderProfile(session, f.Token);

        viewer.ToggleChatModelPin(viewer.ChatModelGroups.Single(group => group.Service == ProviderService.Local).Other
            .Single(row => string.Equals(row.Model?.Id.Value, "model-next", StringComparison.Ordinal)));
        pins.Pin(ProviderService.Local, new("ghost")).Should().Be(PinnedModelChange.Pinned);
        var local = viewer.ChatModelGroups.Single(group => group.Service == ProviderService.Local);
        local.Pinned.Select(row => row.Label).Should().Equal("Synthetic next model", "ghost");
        local.Other.Select(row => row.Label).Should().Equal("Synthetic original model");
        var path = Path.Combine(f.Paths.LocalRoot, "Preferences", "pinned-models.json");
        PinnedModels.Parse(File.ReadAllText(path)).For(ProviderService.Local).Select(id => id.Value).Should().Equal("model-next", "ghost");

        await viewer.ApplyChatModelAsync(local.Pinned[1]);
        (await f.Store.ReadProviderProfile(session, f.Token)).Revision.Should().Be(before.Revision);
        viewer.ChatModelStatus.Should().BeNull();

        File.WriteAllText(path, "not pins");
        viewer.ToggleChatModelPin(local.Pinned[0]);
        viewer.ChatModelStatus.Should().Be(PinnedModelService.UnreadableText);
        viewer.ChatPinsStatus.Should().Be(PinnedModelService.UnreadableText);
        viewer.CanResetChatPins.Should().BeTrue();
        viewer.ChatModelGroups.SelectMany(group => group.Rows).Should().OnlyContain(row => !row.CanPin);
        File.ReadAllText(path).Should().Be("not pins");
        viewer.ResetChatPins();
        viewer.ChatModelStatus.Should().BeNull();
        viewer.CanResetChatPins.Should().BeFalse();
        File.Exists(path).Should().BeFalse();
        (await f.Store.ReadProviderProfile(session, f.Token)).Revision.Should().Be(before.Revision);
        viewer.Close();
    }

    [Fact]
    public async Task AnOnDeviceOnlyChatShowsOnlineServicesUnavailableAndRefusesTheirPicks()
    {
        using var f = new InteractionStorageFixture();
        await f.InitializeAsync();
        var session = f.Request.SessionId;
        var access = new WindowsSqliteSessionWorkspaceTests.Access();
        var workspace = WindowsSqliteSessionWorkspaceTests.Service(f, access);
        await using var admission = new AudioControlAdmission(f.Store, f.Store, new(f.Tasks));
        new LocalProviderProfilePreferences(f.Paths).Save(new(ProviderService.Local,
            [new(ProviderService.Local, new("account"), new(1), new("model"), new("effort"), new("window"))]));
        var services = new ServiceCollection();
        services.AddSingleton<IPreferenceStore>(new LocalPreferenceStore(f.Paths));
        services.AddSingleton(f.Store);
        services.AddSingleton(workspace);
        services.AddSingleton(admission);
        services.AddSingleton<ISecurityAuditLog>(new Audit());
        services.AddSingleton<TimeProvider>(f.Time);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<SessionProviderProfileConfigurationService>>(
            NullLogger<SessionProviderProfileConfigurationService>.Instance);
        ProviderProfileComposition.Configure(services);
        services.AddSingleton<IProviderCapabilityCatalogue>(new Catalogue(f.Time));
        services.AddSingleton<ISessionProviderModeSource>(new OnDeviceOnlyModes());
        await using var provider = services.BuildServiceProvider();
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, providers: provider.GetRequiredService<SessionProviderProfileConfigurationService>());
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single(entry => entry.Authority.SessionId == session));
        var before = await f.Store.ReadProviderProfile(session, f.Token);

        await viewer.OpenChatModelsAsync();
        viewer.ChatModelGroups.Where(group => group.Service != ProviderService.Local)
            .Should().OnlyContain(group => group.Status!.Contains("This session also uses on-device models only.", StringComparison.Ordinal)
                && group.Rows.All(row => !row.Enabled));
        viewer.ModelChipLabel.Should().Be("On-device · Synthetic original model · Synthetic effort");
        await viewer.ApplyChatModelAsync(viewer.ChatModelGroups.Single(group => group.Service == ProviderService.Claude).Rows.Single());

        viewer.ChatModelStatus.Should().StartWith("That choice isn't available because this session uses on-device models only.");
        (await f.Store.ReadProviderProfile(session, f.Token)).Revision.Should().Be(before.Revision);
        viewer.Close();
    }

    private sealed class OnDeviceOnlyModes : ISessionProviderModeSource
    {
        public Kora.Core.Dependencies.ModelProviderMode Observe(Kora.Core.Hosting.HostId<Kora.Core.Hosting.SessionIdentity> session) =>
            Kora.Core.Dependencies.ModelProviderMode.LocalOnly;
    }
}
