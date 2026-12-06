using Avalonia.Controls;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Skills;
using Kora.Core.Customizations;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Skills;
using Kora.Definitions.Skills;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.ArtifactDiscovery;
using Kora.Windows.IntegrationTests.Audio;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed partial class SkillReviewNavigationTests
{
    [WindowsFact]
    public async Task BuiltInSkillsOpenOnTheCustomizationsSkillsTypeAndSharedSourcesReuseTheirWindowWithoutRegistrationChanges()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            var preferences = new LocalSharedSkillPreferences(f);
            var source = new SharedSkillSource(Guid.NewGuid(), ".agents\\skills", new string('a', 48));
            preferences.Save([source]);
            var before = File.ReadAllBytes(Path.Combine(f.LocalRoot, "Preferences", "shared-skill-sources.json"));
            var reader = new NoSourceOperations();
            var discovery = new SharedSkillDiscoveryService(preferences, reader, f.SharedAdmission, f.Audit,
                NullLogger<SharedSkillDiscoveryService>.Instance);
            await using var host = CustomizationWindowTests.OwnedHost.Create(f);
            using var sharedController = SharedController(f, discovery);
            var navigation = new CustomizationSkillReviewNavigation(host.Controller, sharedController, static _ => false);
            SharedSkillSourcesWindow? shared = null;
            var customizationOpens = 0;
            var sharedOpens = 0;
            using var one = Window.WindowOpenedEvent.AddClassHandler<CustomizationWindow>((_, _) => customizationOpens++);
            using var two = Window.WindowOpenedEvent.AddClassHandler<SharedSkillSourcesWindow>((view, _) => { shared = view; sharedOpens++; });
            using var request = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Presentation);
            navigation.TryOpen(SkillReviewSurface.BundledPackages, static () => true).Should().BeTrue();
            var customizations = host.Window ?? throw new InvalidOperationException("Customizations did not open.");
            customizations.Kind.Should().Be(CustomizationKind.Skill);
            customizations.Search.Text = "unsaved filter";
            navigation.TryOpen(SkillReviewSurface.BundledPackages, static () => true).Should().BeTrue();
            customizationOpens.Should().Be(1);
            customizations.Search.Text.Should().Be("unsaved filter");
            host.Controller.OpenSharedSkillSources = sharedController.Open;
            customizations.View.SharedSkills.IsVisible.Should().BeTrue("the Skills type links to skills shared in profile folders");
            customizations.View.SharedSkills.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            sharedOpens.Should().Be(1);
            var sharedView = shared ?? throw new InvalidOperationException("The shared inspector did not open.");
            await WhenEnabled(sharedView.FindControl<Button>("SearchSharedPackages")!).WaitAsync(f.Token);
            sharedView.RegisteredSources.Should().Equal(source);
            sharedView.FindControl<TextBox>("SharedQuery")!.Text = "unsaved shared query";
            navigation.TryOpen(SkillReviewSurface.SharedSources, static () => true).Should().BeTrue();
            sharedOpens.Should().Be(1);
            sharedView.FindControl<TextBox>("SharedQuery")!.Text.Should().Be("unsaved shared query");
            reader.Calls.Should().Be(0);
            File.ReadAllBytes(Path.Combine(f.LocalRoot, "Preferences", "shared-skill-sources.json")).Should().Equal(before);
            sharedController.Dispose();
            sharedView.IsVisible.Should().BeFalse();
            navigation.TryOpen(SkillReviewSurface.SharedSources, static () => true).Should().BeFalse();
            sharedOpens.Should().Be(1);
        });
    }

    [Theory]
    [InlineData("host")]
    [InlineData("eligibility")]
    public async Task RequestedReviewFailureNeverOpensAnAlternateSurface(string reason)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            await using var host = CustomizationWindowTests.OwnedHost.Create(f);
            host.OwnsHost = reason is not "host";
            using var sharedController = SharedController(f, f.SharedSkills);
            var navigation = new CustomizationSkillReviewNavigation(host.Controller, sharedController, static _ => false);
            var opens = 0;
            using var one = Window.WindowOpenedEvent.AddClassHandler<CustomizationWindow>((_, _) => opens++);
            using var two = Window.WindowOpenedEvent.AddClassHandler<SharedSkillSourcesWindow>((_, _) => opens++);
            navigation.TryOpen(SkillReviewSurface.BundledPackages, () => reason is not "eligibility").Should().BeFalse();
            (await host.Controller.OpenBuiltInSkillAsync(EmbeddedSkillCatalogue.Load().Packages[0].Manifest.Id,
                () => reason is not "eligibility")).Should().BeFalse();
            opens.Should().Be(0);
        });
    }

    [Fact]
    public async Task DisposalDuringNativeShowCannotReviveOrReportAnOpenedSharedSourcesWindow()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            using var controller = SharedController(f, f.SharedSkills);
            Window? opened = null;
            using var two = Window.WindowOpenedEvent.AddClassHandler<SharedSkillSourcesWindow>((view, _) =>
            {
                opened = view;
                view.FindControl<TextBox>("SharedQuery")!.Text = "private opening query";
                controller.Dispose();
                view.FindControl<TextBox>("SharedQuery")!.Text.Should().BeEmpty();
            });
            controller.TryOpen(static () => true).Should().BeFalse();
            opened.Should().NotBeNull();
            opened!.IsVisible.Should().BeFalse();
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidMetadataOrVoiceOriginRetainsSeparateTruthfulNativeRecoveryWithoutDiscovery(bool voice)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            if (!voice)
            {
                File.WriteAllText(Path.Combine(f.LocalRoot, "Preferences", "shared-skill-sources.json"), "not valid registration metadata");
            }
            var reader = new NoSourceOperations();
            var discovery = new SharedSkillDiscoveryService(new(f), reader, f.SharedAdmission, f.Audit,
                NullLogger<SharedSkillDiscoveryService>.Instance);
            using var controller = SharedController(f, discovery);
            SharedSkillSourcesWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SharedSkillSourcesWindow>((view, _) => window = view);
            using var request = HostActivity.BeginRoot(HostRequest.Create(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi),
                HostActivityLayer.Application, HostOperation.Presentation);
            controller.TryOpen(static () => true).Should().BeTrue();
            var view = window ?? throw new InvalidOperationException("The shared inspector did not open.");
            await WhenEnabled(view.FindControl<Button>("SearchSharedPackages")!).WaitAsync(f.Token);
            view.FindControl<TextBlock>("SharedStatus")!.Text.Should().Contain("Shared source unavailable:")
                .And.NotContain("not valid registration metadata");
            view.RegisteredSources.Should().BeEmpty();
            reader.Calls.Should().Be(0);
        });
    }

    private static NativeUxFixtureSession Fixture()
    {
        var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
        Directory.CreateDirectory(parent);
        return new(parent);
    }

    private static SharedSkillSourcesWindowController SharedController(NativeUxFixtureSession f, SharedSkillDiscoveryService discovery) =>
        new(f.Main, discovery, static () => true, NullLogger<SharedSkillSourcesWindowController>.Instance);

    private static Task WhenEnabled(Button button)
    {
        if (button.IsEnabled) { return Task.CompletedTask; }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        button.PropertyChanged += Changed;
        return completion.Task;
        void Changed(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
        {
            if (args.Property == Avalonia.Input.InputElement.IsEnabledProperty && button.IsEnabled)
            {
                button.PropertyChanged -= Changed;
                completion.TrySetResult();
            }
        }
    }

    private sealed class NoSourceOperations : ISharedSkillSourceReader
    {
        public int Calls { get; private set; }
        public ValueTask<SharedSkillSource> SelectAsync(string selectedRoot, CancellationToken cancellationToken)
        { Calls++; throw new InvalidOperationException("Navigation must not select a root."); }
        public ValueTask<SharedSkillCatalogue> DiscoverAsync(SharedSkillSource source, CancellationToken cancellationToken)
        { Calls++; throw new InvalidOperationException("Navigation must not discover or verify source content."); }
    }
}
