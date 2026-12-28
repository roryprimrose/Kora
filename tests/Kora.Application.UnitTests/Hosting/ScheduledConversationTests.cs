using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Automations;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Core.Storage;

namespace Kora.Application.UnitTests.Hosting;

public sealed class ScheduledConversationTests
{
    private static readonly ProviderProfileTuple Model = new(ProviderService.Claude, new("account"), new(1),
        new("model-a"), new("low"), new("standard"));

    [Theory]
    [InlineData(true, null, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void ModelCurrencyRequiresTheOwnerAndAnyCapturedPrivateMetadata(bool dispatch, bool? metadata, bool expected)
    {
        var owner = new Owner { CanDispatch = dispatch };
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.Scheduled), Model, owner);
        if (metadata is { } current) { scheduled.PrivateMetadata = (Observation(), () => current); }
        scheduled.ModelCurrent().Should().Be(expected);
    }

    [Theory]
    [InlineData("none", true)]
    [InlineData("manage", false)]
    [InlineData("inspect", false)]
    [InlineData("control", false)]
    [InlineData("revision", false)]
    public void PrivateSourceRetiresWhenManagementOrPrivateAccessChanges(string change, bool expected)
    {
        var owner = new Owner();
        var access = new Access();
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.Scheduled), Model, owner);
        scheduled.BindPrivateSource(access).Should().BeTrue();
        switch (change)
        {
            case "manage": owner.CanManage = false; break;
            case "inspect": access.CanInspect = false; break;
            case "control": access.CanControl = false; break;
            case "revision": access.ControlRevision++; break;
        }
        scheduled.Current().Should().Be(expected);
        access.ControlRevision++;
        access.CanInspect = access.CanControl = owner.CanManage = true;
        scheduled.BindPrivateSource(access).Should().BeFalse("a retired private source is never replaced");
    }

    [Theory]
    [InlineData(ModelProviderMode.HostedPreferred, ProviderService.Claude, true)]
    [InlineData(ModelProviderMode.HostedPreferred, ProviderService.Local, true)]
    [InlineData(ModelProviderMode.LocalOnly, ProviderService.Local, true)]
    [InlineData(ModelProviderMode.LocalFirst, ProviderService.Local, true)]
    [InlineData(ModelProviderMode.LocalOnly, ProviderService.Copilot, false)]
    [InlineData(ModelProviderMode.Unknown, ProviderService.Local, false)]
    public void ScheduledModelMustBeAllowedByTheChatsProcessingMode(ModelProviderMode mode, ProviderService service, bool expected) =>
        ScheduledConversation.Allows(mode, service).Should().Be(expected);

    [Fact]
    public void PromptWithoutVisibleWordsStillNamesTheScheduledSession()
    {
        const string prompt = "\u200B";
        Kora.Core.Conversation.ConversationText.Validate(prompt, submission: true);
        var scheduled = new ScheduledConversation(HostRequest.Create(RequestOrigin.Scheduled), Model, new Owner());
        scheduled.Target(prompt).Metadata!.Name.Should().Be(new SessionName("Scheduled session"));
        scheduled.Target("Check builds").Metadata!.Name.Should().Be(new SessionName("Check builds"));
    }

    private static ProviderCatalogueObservation Observation() => new(Enum.GetValues<LocalProviderInstallation>()[0],
        [.. new[] { ProviderService.Local, ProviderService.Copilot, ProviderService.Claude, ProviderService.Codex }
            .Select(service => new ProviderCapabilityCatalogue(service, ProviderCatalogueStatus.Unavailable, null, new(1),
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddMinutes(1), []))]);

    private sealed class Owner : IAutomationAdmission
    {
        public bool CanDispatch { get; set; } = true;
        public bool CanManage { get; set; } = true;
    }

    private sealed class Access : ISessionWorkspaceAccess
    {
        public bool CanInspect { get; set; } = true;
        public bool CanControl { get; set; } = true;
        public long ControlRevision { get; set; } = 1;
    }
}
