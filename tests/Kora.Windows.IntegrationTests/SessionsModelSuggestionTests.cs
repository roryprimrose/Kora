using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Core.Auditing;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;
using Kora.Core.Tools;
using Kora.Windows.IntegrationTests.Storage;
using Kora.Windows.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection("Host tracing")]
public sealed class SessionsModelSuggestionTests
{
    [Fact]
    public async Task ComposerChipShowsAWaitingModelSuggestionWithoutApplyingIt()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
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
        services.AddSingleton<IProviderCapabilityCatalogue>(new SessionsProviderProfileTests.Catalogue(f.Time));
        await using var provider = services.BuildServiceProvider();
        var providers = provider.GetRequiredService<SessionProviderProfileConfigurationService>();
        var sink = new WindowsSqliteEvidenceSink(f.Paths);
        sink.Initialize();
        var viewer = new SessionsViewModel(workspace,
            new DurableEvidenceQuery(new WindowsSqliteEvidenceReader(sink), access, f.Time, NullLogger<DurableEvidenceQuery>.Instance),
            access, NullLogger<SessionsViewModel>.Instance, providers: providers);
        await viewer.RefreshAsync();
        await viewer.SelectAsync(viewer.Sessions.Single(entry => entry.Authority.SessionId == session));
        await viewer.OpenChatModelsAsync();
        var before = await f.Store.ReadProviderProfile(session, f.Token);
        viewer.ChatModelStatus.Should().BeNull();

        using (HostActivity.BeginRoot(new(new(Guid.NewGuid()), session, new(Guid.NewGuid()), RequestOrigin.LocalUi),
            HostActivityLayer.Application, HostOperation.Request))
        {
            (await providers.InvokeToolAsync(ProviderSettingsTools.SessionPropose,
                """{"service":"Local","model":"model-next","account":"account","binding":1}""", static () => true, f.Token))
                .Outcome.Should().Be(CapabilityOutcome.Succeeded);
        }

        viewer.ModelChipDescription.Should().EndWith(ModelSelectionText.SuggestionWaiting);
        viewer.ChatModelStatus.Should().Be(ModelSelectionText.SuggestionWaiting);
        viewer.ModelChipLabel.Should().Be("On-device · Synthetic original model · Synthetic effort");
        var after = await f.Store.ReadProviderProfile(session, f.Token);
        (after.Revision, after.Desired.Serialize()).Should().Be((before.Revision, before.Desired.Serialize()));

        providers.DiscardSuggestion(session);
        viewer.ChatModelStatus.Should().BeNull();
        viewer.ModelChipDescription.Should().NotContain("suggested");
        viewer.Close();
    }

    private sealed class Audit : ISecurityAuditLog
    {
        public void Write(SecurityAuditEvent auditEvent) { }
    }
}
