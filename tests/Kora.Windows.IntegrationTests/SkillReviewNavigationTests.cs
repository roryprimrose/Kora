using Avalonia.Controls;
using System.Text;
using Avalonia.VisualTree;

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
            view.FindControl<TextBlock>("SharedStatus")!.Text.Should()
                .Contain("The shared source could not be read or changed. Nothing was enabled or sent to a model.")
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

    [WindowsFact]
    public async Task Numbered_voice_reads_and_separate_unregister_confirm_keep_voice_audit_and_never_speak_paths()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            var source = new SharedSkillSource(Guid.NewGuid(), ".agents\\skills", new string('a', 48));
            var other = new SharedSkillSource(Guid.NewGuid(), ".other\\skills", new string('b', 48));
            var preferences = new LocalSharedSkillPreferences(f);
            preferences.Save([other, source]);
            var reader = new InspectSourceReader(source);
            var discovery = new SharedSkillDiscoveryService(preferences, reader, f.SharedAdmission, f.Audit,
                NullLogger<SharedSkillDiscoveryService>.Instance);
            using var controller = SharedController(f, discovery);
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            controller.TryOpen(static () => true, refresh: false).Should().BeTrue();
            var spoken = new List<string>();
            Task Speak(string text, Func<bool> current, CancellationToken token)
            {
                current().Should().BeTrue();
                token.ThrowIfCancellationRequested();
                spoken.Add(text);
                return Task.CompletedTask;
            }
            Task<string> Run(string phrase) => controller.ExecuteCommandAsync(SkillReviewCommand.Parse(phrase, "Kora")!,
                RequestOrigin.ActivatedVoice, static () => true, static () => true, Speak);
            (await Run("refresh shared skill sources")).Should().Contain("2 sources");
            var view = controller.View!;
            view.FindControl<ComboBox>("SourceSelector")!.ItemsSource!.Cast<string>().Last().Should().StartWith("Shared skill source 2");
            var list = controller.CaptureInputEligibility();
            (await Run("discover shared skill source 2")).Should().Contain("1 local snapshots");
            list().Should().BeFalse();
            view.SelectedSource.Should().Be(source);
            (await Run("verify shared skill package 1")).Should().Contain("still matches");
            reader.Text += "\nChanged revision";
            (await Run("verify shared skill package 1")).Should().Contain("stale");
            reader.Scans.Should().Be(3);
            (await Run("review shared skill source unregister 2")).Should().Contain("separate exact confirmation");
            preferences.Load().Should().Equal(other, source);
            var dialog = view.Owner.OwnedWindows.Single();
            dialog.GetVisualDescendants().OfType<Button>().Single(button =>
                button.Content is string text && text.StartsWith("Unregister source:", StringComparison.Ordinal)).IsEnabled.Should().BeFalse();
            (await Run("confirm shared skill source unregister")).Should().Contain("unregistered");
            preferences.Load().Should().Equal(other);
            view.Owner.OwnedWindows.Should().BeEmpty();
            reader.Selections.Should().Be(0);
            reader.Scans.Should().Be(3);
            spoken.Should().OnlyContain(text => !text.Contains(source.ProfileRelativeRoot, StringComparison.Ordinal)
                && !text.Contains(source.DirectoryIdentity, StringComparison.Ordinal) && !text.Contains("SKILL.md", StringComparison.Ordinal));
            spoken.Last().Should().Contain("shared skill source 2").And.Contain("registration and local snapshots")
                .And.Contain("files, enablement and grants will not change").And.Contain("fresh folder selection");
        });
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("selection")]
    [InlineData("list")]
    [InlineData("native-cancel")]
    [InlineData("authority")]
    [InlineData("speech")]
    [InlineData("closed")]
    public async Task Spoken_withdrawal_rejects_stale_selection_list_review_and_failed_readback_without_deleting_registration(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            var source = new SharedSkillSource(Guid.NewGuid(), ".agents\\skills", new string('a', 48));
            var other = new SharedSkillSource(Guid.NewGuid(), ".other\\skills", new string('b', 48));
            var preferences = new LocalSharedSkillPreferences(f);
            preferences.Save([source, other]);
            using var controller = SharedController(f, new(preferences, new NoSourceOperations(), f.SharedAdmission, f.Audit,
                NullLogger<SharedSkillDiscoveryService>.Instance));
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            controller.TryOpen(static () => true, refresh: false).Should().BeTrue();
            var view = controller.View!;
            view.SetSources([source, other]);
            var current = true;
            Task Speak(string _, Func<bool> admitted, CancellationToken token)
            {
                if (boundary is "speech") { throw new InvalidOperationException("Synthetic failed speech."); }
                admitted().Should().BeTrue();
                return Task.CompletedTask;
            }
            Task<string> Run(string phrase) => controller.ExecuteCommandAsync(SkillReviewCommand.Parse(phrase, "Kora")!,
                RequestOrigin.ActivatedVoice, () => current, () => current, Speak);
            var review = () => Run("review shared skill source unregister 1");
            if (boundary is "speech") { await review.Should().ThrowAsync<InvalidOperationException>(); }
            else
            {
                await review();
                if (boundary is "selection") { view.SelectSource(2); }
                if (boundary is "list") { view.SetSources([source, other]); }
                if (boundary is "authority") { current = false; }
                if (boundary is "closed") { controller.Dispose(); }
                if (boundary is "native-cancel")
                {
                    view.Owner.OwnedWindows.Single().GetVisualDescendants().OfType<Button>()
                        .Single(button => button.Content is string text && string.Equals(text, "Cancel", StringComparison.Ordinal))
                        .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { });
                }
                if (boundary is "cancel") { (await Run("cancel shared skill source unregister")).Should().Contain("cancelled"); }
            }
            var confirm = () => Run("confirm shared skill source unregister");
            await confirm.Should().ThrowAsync<InvalidOperationException>();
            preferences.Load().Should().Equal(source, other);
            controller.Dispose();
        });
    }

    [WindowsFact]
    public async Task Invalid_displayed_numbers_and_late_read_disclosure_never_select_another_source()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = Fixture();
            await f.InitializeAsync();
            var source = new SharedSkillSource(Guid.NewGuid(), ".agents\\skills", new string('a', 48));
            var preferences = new LocalSharedSkillPreferences(f);
            preferences.Save([source]);
            var reader = new InspectSourceReader(source);
            using var controller = SharedController(f, new(preferences, reader, f.SharedAdmission, f.Audit,
                NullLogger<SharedSkillDiscoveryService>.Instance));
            using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
                HostActivityLayer.Application, HostOperation.Request);
            controller.TryOpen(static () => true, refresh: false).Should().BeTrue();
            var view = controller.View!;
            view.SetSources([source]);
            Task<string> Run(string phrase, Func<string, Func<bool>, CancellationToken, Task>? speak = null) =>
                controller.ExecuteCommandAsync(SkillReviewCommand.Parse(phrase, "Kora")!, RequestOrigin.ActivatedVoice,
                    static () => true, static () => true, speak ?? ((_, _, _) => Task.CompletedTask));
            await ((Func<Task>)(async () => await Run("discover shared skill source 2"))).Should().ThrowAsync<InvalidOperationException>();
            await ((Func<Task>)(async () => await Run("verify shared skill package 1"))).Should().ThrowAsync<InvalidOperationException>();
            reader.Scans.Should().Be(0);
            await ((Func<Task>)(async () => await Run("discover shared skill source 1", (_, _, _) =>
            {
                view.SetSources([source]);
                return Task.CompletedTask;
            }))).Should().ThrowAsync<InvalidOperationException>();
            reader.Scans.Should().Be(0);
            view.SelectedPackage.Should().BeNull();
            preferences.Load().Should().Equal(source);
        });
    }

    private sealed class InspectSourceReader(SharedSkillSource source) : ISharedSkillSourceReader
    {
        public int Scans { get; private set; }
        public int Selections { get; private set; }
        public string Text { get; set; } = "---\nname: test\nversion: 1.0.0\ndescription: Local inspect\n---\nPrivate instructions";
        public ValueTask<SharedSkillSource> SelectAsync(string selectedRoot, CancellationToken cancellationToken)
        { Selections++; throw new InvalidOperationException("Voice must not register a folder."); }
        public ValueTask<SharedSkillCatalogue> DiscoverAsync(SharedSkillSource requested, CancellationToken cancellationToken)
        {
            requested.Should().Be(source);
            Scans++;
            return ValueTask.FromResult(new SharedSkillCatalogue(source,
                [SharedSkillSnapshot.Parse(source.Id, "test\\SKILL.md", Encoding.UTF8.GetBytes(Text), false)]));
        }
    }
}
