using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Dependencies;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class RequestOnlyModelSelectionTests
{
    [Fact]
    public async Task ServiceQualificationResolvesAnExactTupleWithoutWritingDefaults()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();
        var command = new ModelChangeCommand(ModelChangeKind.RequestOnly, ProviderService.Local, "Advertised fake model");
        var profile = RequestOnlyModelSelection.Resolve(draft, command);
        profile.Service.Should().Be(ProviderService.Local);
        profile.Model.Value.Should().Be("exact-model");
        profile.Reasoning.Value.Should().Be("managed-effort");
        profile.Context.Value.Should().Be("managed-window");
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(null, "Advertised fake model", null)]
    [InlineData(ProviderService.Codex, "Advertised fake model", null)]
    [InlineData(ProviderService.Local, "missing", null)]
    [InlineData(ProviderService.Local, "Advertised fake model", "missing")]
    public async Task AmbiguousUnsupportedAndUnknownChoicesNeverSelectASubstitute(ProviderService? service, string model, string? effort)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();
        Action resolve = () => RequestOnlyModelSelection.Resolve(draft,
            new(ModelChangeKind.RequestOnly, service, model, effort));
        resolve.Should().Throw<InvalidOperationException>();
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task RequestOnlyReviewCannotLiftLocalOnlyProcessing()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Modes.Mode = ModelProviderMode.LocalOnly;
        var draft = await f.Inspect();
        Action resolve = () => RequestOnlyModelSelection.Resolve(draft,
            new(ModelChangeKind.RequestOnly, ProviderService.Copilot, "Advertised fake model"));
        resolve.Should().Throw<InvalidOperationException>().WithMessage("*on-device models only*");
        f.Snapshot.Revision.Should().Be(0);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("managed-effort", null)]
    [InlineData("managed-effort", "missing")]
    [InlineData("managed-effort", "managed-window")]
    public async Task MultipleOptionsRequireExactExplicitChoices(string? effort, string? context)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();
        var command = new ModelChangeCommand(ModelChangeKind.RequestOnly, ProviderService.Local, "exact-model", effort)
        { RequestContext = context };
        if (context is "managed-window")
        {
            var profile = RequestOnlyModelSelection.Resolve(draft, command);
            profile.Reasoning.Value.Should().Be("managed-effort");
            profile.Context.Value.Should().Be(context);
        }
        else
        {
            Action resolve = () => RequestOnlyModelSelection.Resolve(draft, command);
            resolve.Should().Throw<InvalidOperationException>().WithMessage("*explicitly*");
        }
        f.Profiles.Preferences.Writes.Should().Be(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HeldSettingsAndPersistentCommandsCannotEnterRequestOnlyResolution(bool held)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Snapshot = f.Snapshot with { Held = held };
        var draft = await f.Inspect();
        Action resolve = () => RequestOnlyModelSelection.Resolve(draft,
            new(held ? ModelChangeKind.RequestOnly : ModelChangeKind.SessionModel, ProviderService.Local, "exact-model"));
        resolve.Should().Throw<InvalidOperationException>();
    }
}
