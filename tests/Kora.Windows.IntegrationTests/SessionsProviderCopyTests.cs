using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Voice;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SessionsProviderCopyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CopyCommandReviewsBothSessionsBeforeDestinationOnlySave(bool inherit) => HeadlessSession.RunAsync(async () =>
    {
        await using var f = await NativeCopyFixture.Create(inherit);
        var sourceBefore = await f.Storage.Store.ReadProviderProfile(f.Source, f.Storage.Token);
        var destinationBefore = await f.Storage.Store.ReadProviderProfile(f.Destination, f.Storage.Token);
        using var review = await f.Review();
        review.RootElement.GetProperty("scope").GetString().Should().Contain("Only the explicit destination changes");
        review.RootElement.GetProperty("source").GetProperty("Session").GetProperty("SessionId").GetProperty("Value")
            .GetGuid().Should().Be(f.Source.Value);
        review.RootElement.GetProperty("destination").GetProperty("Session").GetProperty("SessionId").GetProperty("Value")
            .GetGuid().Should().Be(f.Destination.Value);
        review.RootElement.GetProperty("previous").GetProperty("Service").GetString().Should().Be("Copilot");
        review.RootElement.GetProperty("proposed").GetProperty("Service").GetString().Should().Be(inherit ? null : "Claude");
        review.RootElement.GetProperty("proposed").GetProperty("Model").ValueKind.Should().Be(JsonValueKind.Null);
        review.RootElement.GetProperty("ResultingEffective").ValueKind.Should().Be(JsonValueKind.Null);
        review.RootElement.GetProperty("sourceStatus").GetString().Should().Contain("Unavailable");
        (await f.Storage.Store.ReadProviderProfile(f.Destination, f.Storage.Token)).Revision.Should().Be(destinationBefore.Revision);
        var confirmation = review.RootElement.GetProperty("confirmation").GetString()!;
        await f.Run(confirmation);
        f.Native.Main.ResponseTitle.Should().Be("Exact session provider policy committed.");
        var saved = await f.Storage.Store.ReadProviderProfile(f.Destination, f.Storage.Token);
        saved.Desired.Serialize().Should().Be(sourceBefore.Desired.Serialize());
        saved.Revision.Should().Be(destinationBefore.Revision + 1);
        (await f.Storage.Store.ReadProviderProfile(f.Source, f.Storage.Token)).Should().BeEquivalentTo(sourceBefore);
        f.Preferences.Load().Should().BeNull();
        f.Storage.Count("host_questions").Should().Be(0);
        f.Storage.Count("scoped_grants").Should().Be(0);
        await f.Run(confirmation);
        f.Native.Main.ResponseTitle.Should().Be("Session provider policy not confirmed.");
        (await f.Storage.Store.ReadProviderProfile(f.Destination, f.Storage.Token)).Revision.Should().Be(saved.Revision);
    });

    [Theory]
    [InlineData("source")] [InlineData("destination")] [InlineData("private")] [InlineData("control")]
    [InlineData("replacement")] [InlineData("expiry")] [InlineData("same")] [InlineData("label")]
    public Task CopyCommandRefusesStaleReplacedOrInvalidReviews(string change) => HeadlessSession.RunAsync(async () =>
    {
        await using var f = await NativeCopyFixture.Create(inherit: false);
        using var review = await f.Review();
        switch (change)
        {
            case "source": await f.SetService(f.Source, ProviderService.Copilot); break;
            case "destination": await f.SetService(f.Destination, ProviderService.Local); break;
            case "private": f.Access.CanInspect = false; f.Access.ControlRevision++; break;
            case "control": f.Access.ControlRevision++; break;
            case "replacement":
                using (var replacement = await f.Review())
                {
                    replacement.RootElement.GetProperty("confirmation").GetString().Should()
                        .NotBe(review.RootElement.GetProperty("confirmation").GetString());
                }
                break;
            case "expiry": f.Storage.Time.Now = f.Storage.Time.Now.AddMinutes(5); break;
            case "same":
            case "label":
                var source = change is "same" ? f.Destination.Value.ToString("D") : "selected";
                await f.Run($"copy providers.session.profile from {source} to {f.Destination.Value:D}");
                f.Native.Main.ResponseTitle.Should().Be("Exact session provider syntax required.");
                break;
        }
        var before = await f.Storage.Store.ReadProviderProfile(f.Destination, f.Storage.Token);
        await f.Run(review.RootElement.GetProperty("confirmation").GetString()!);
        f.Native.Main.ResponseTitle.Should().Be("Session provider policy not confirmed.");
        (await f.Storage.Store.ReadProviderProfile(f.Destination, f.Storage.Token)).Should().BeEquivalentTo(before);
    });

    private sealed class NativeCopyFixture : IAsyncDisposable
    {
        internal InteractionStorageFixture Storage { get; } = new();
        internal WindowsSqliteSessionWorkspaceTests.Access Access { get; } = new();
        internal AudioControlAdmission Admission { get; private set; } = null!;
        internal NativeUxFixtureSession Native { get; } = new(Path.GetFullPath("."));
        private SessionProviderProfileConfigurationService Profiles { get; set; } = null!;
        internal LocalProviderProfilePreferences Preferences { get; private set; } = null!;
        internal HostId<SessionIdentity> Source { get; private set; }
        internal HostId<SessionIdentity> Destination { get; private set; }

        internal static async Task<NativeCopyFixture> Create(bool inherit)
        {
            var f = new NativeCopyFixture();
            try
            {
                await f.Storage.InitializeAsync();
                f.Source = f.Storage.Request.SessionId;
                f.Storage.Request = InteractionStorageFixture.NewRequest();
                await f.Storage.AdmitAsync(newSession: true);
                f.Destination = f.Storage.Request.SessionId;
                var workspace = WindowsSqliteSessionWorkspaceTests.Service(f.Storage, f.Access);
                f.Admission = new(f.Storage.Store, f.Storage.Store, new(f.Storage.Tasks));
                f.Preferences = new(f.Storage.Paths);
                var catalogue = new UnavailableProviderCapabilityCatalogue(new SessionsProviderProfileTests.Installation(), f.Storage.Time);
                var app = new ProviderProfileConfigurationService(f.Preferences, catalogue, f.Admission, new SessionsProviderProfileTests.Audit(), f.Storage.Time);
                f.Profiles = new SessionProviderProfileConfigurationService(workspace, f.Storage.Store, f.Preferences, catalogue, f.Storage.Time,
                    NullLogger<SessionProviderProfileConfigurationService>.Instance, app);
                if (!inherit) { await f.SetService(f.Source, ProviderService.Claude); }
                await f.SetService(f.Destination, ProviderService.Copilot);
                await f.Native.InitializeAsync();
                f.Native.Main.BindSessionProviderProfiles(f.Profiles);
                return f;
            }
            catch { await f.DisposeAsync(); throw; }
        }

        internal async Task SetService(HostId<SessionIdentity> session, ProviderService service)
        {
            var draft = await Profiles.Inspect(session, RequestOrigin.LocalUi, static () => true, Storage.Token);
            await Profiles.Confirm(Profiles.SelectService(draft, service), RequestOrigin.LocalUi, static () => true, Storage.Token);
        }

        internal async Task Run(string command)
        {
            Native.Main.CommandText = command;
            await Native.Main.RunTypedCommand.ExecuteAsync();
        }

        internal async Task<JsonDocument> Review()
        {
            await Run($"copy providers.session.profile from {Source.Value:D} to {Destination.Value:D}");
            Native.Main.ResponseTitle.Should().Be("Review sparse provider copy; nothing saved.");
            return JsonDocument.Parse(Native.Main.ResponseBody);
        }

        public async ValueTask DisposeAsync()
        {
            await Native.DisposeAsync();
            if (Admission is not null) { await Admission.DisposeAsync(); }
            Storage.Dispose();
        }
    }
}
