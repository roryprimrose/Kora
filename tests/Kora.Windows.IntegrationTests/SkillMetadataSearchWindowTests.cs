using System.Globalization;
using System.Text;
using System.Text.Json;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Skills;
using Kora.Application.Configuration;
using Kora.Application.Skills;
using Kora.Definitions.Skills;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Audio;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SkillMetadataSearchWindowTests
{
    private static readonly int[] OrderEdits = [1, 2, 0];
    private static readonly string[] SharedOrderLayout = ["SharedOrder", "SearchSharedPackages", "ClearSharedSearch"];
    private static readonly string[] SharedButtons = ["RegisterSource", "RefreshSources", "DiscoverSource", "VerifyRevision",
        "UnregisterSource", "SearchSharedPackages", "ClearSharedSearch"];

    [WindowsFact]
    public async Task SharedOrderingKeepsUnknownRowsAndRetiresGenerationWithoutAnySourceManagementCalls()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var calls = 0;
            Task Callback() { calls++; return Task.CompletedTask; }
            var window = new SharedSkillSourcesWindow(Callback, Callback, Callback, Callback, Callback);
            window.Show();
            try
            {
                var source = Source();
                var unknown = SharedSkillSnapshot.Parse(source.Id, "private\\SKILL.md", [0xff], true, ["private\\hidden.ps1"]);
                var z = Snapshot(source, "z", "z", "Description");
                var a = Snapshot(source, "a", "a", "Description");
                var catalogue = new SharedSkillCatalogue(source, [unknown, z, a]);
                window.SetSources([source]);
                window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                window.SetCatalogue(catalogue);
                var order = window.FindControl<ComboBox>("SharedOrder")!;
                var selector = window.FindControl<ComboBox>("SharedPackageSelector")!;
                AssertOrderSelector(window, order);
                order.SelectedIndex.Should().Be(0);
                foreach (var mode in OrderEdits)
                {
                    selector.SelectedIndex = 0;
                    var generation = window.CatalogueGeneration;
                    order.SelectedIndex = mode;
                    window.CatalogueGeneration.Should().BeGreaterThan(generation);
                    window.SelectedSource.Should().BeSameAs(source);
                    selector.Items.Should().BeEmpty();
                    AssertPrivatePanesEmpty(window);
                    Click(window, "SearchSharedPackages");
                    selector.SelectedIndex.Should().Be(-1);
                    var expected = mode switch { 1 => new[] { a, z, unknown }, 2 => new[] { z, a, unknown }, _ => new[] { unknown, z, a } };
                    for (var index = 0; index < expected.Length; index++)
                    {
                        selector.SelectedIndex = index;
                        window.SelectedPackage.Should().BeSameAs(expected[index]);
                    }
                }
                window.SetBusy(true);
                order.IsEnabled.Should().BeFalse();
                window.SetBusy(false);
                order.IsEnabled.Should().BeTrue();
                order.SelectedIndex = -1;
                Click(window, "SearchSharedPackages");
                window.FindControl<TextBlock>("SharedSearchStatus")!.Text.Should()
                    .Be("The catalogue search was rejected. No results or selection were shown. Check the displayed search format and filter choices, then choose Search.");
                AssertPrivatePanesEmpty(window);
                Click(window, "ClearSharedSearch");
                order.SelectedIndex.Should().Be(0);
                selector.SelectedIndex.Should().Be(-1);
                order.SelectedIndex = 2;
                window.ClearCatalogue();
                AssertReset(window);
                window.SetCatalogue(catalogue);
                order.SelectedIndex = 1;
                window.SetSources([source]);
                AssertReset(window);
                window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                window.SetCatalogue(catalogue);
                order.SelectedIndex = 2;
                window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
                AssertReset(window);
                Click(window, "SearchSharedPackages");
                calls.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(700)]
    [InlineData(1050)]
    public async Task OrderSelectorsAndSearchActionsRemainReachableAtSupportedWidths(int width)
    {
        await HeadlessSession.RunAsync(() =>
        {
            var shared = SharedWindow();
            foreach (var window in new Window[] { shared })
            {
                window.Width = width;
                window.Show();
                try
                {
                    window.UpdateLayout();
                    foreach (var name in SharedOrderLayout)
                    {
                        var control = Find<Control>(window, name)!;
                        var position = control.TranslatePoint(default, window)!.Value;
                        control.Bounds.Width.Should().BeGreaterThan(0);
                        control.Bounds.Height.Should().BeGreaterThan(0);
                        position.X.Should().BeGreaterThanOrEqualTo(0);
                        position.Y.Should().BeGreaterThanOrEqualTo(0);
                        (position.X + control.Bounds.Width).Should().BeLessThanOrEqualTo(window.ClientSize.Width);
                        (position.Y + control.Bounds.Height).Should().BeLessThanOrEqualTo(window.ClientSize.Height);
                    }
                }
                finally { window.Close(); }
            }
        });
    }

    private static void AssertOrderSelector(Window window, ComboBox selector)
    {
        selector.Items.Should().Equal("Source order", "Name ascending (ordinal)", "Name descending (ordinal)");
        AutomationProperties.GetName(selector).Should().Contain("source default").And.Contain("unknown names last");
        selector.Focusable.Should().BeTrue();
        window.GetVisualDescendants().OfType<Label>().Should().ContainSingle(label => ReferenceEquals(label.Target, selector));
    }

    private static void AssertDigestField(Window window, TextBox input)
    {
        AutomationProperties.GetName(input).Should().Contain("empty means Any").And.Contain("lowercase SHA-256");
        input.IsUndoEnabled.Should().BeFalse();
        window.GetVisualDescendants().OfType<Label>().Should().ContainSingle(label => ReferenceEquals(label.Target, input));
    }

    [Theory]
    [InlineData("discover", false)]
    [InlineData("verify", false)]
    [InlineData("discover-failure", false)]
    [InlineData("verify-failure", false)]
    [InlineData("close", false)]
    [InlineData("privacy", false)]
    [InlineData("discover", true)]
    [InlineData("verify", true)]
    [InlineData("discover-failure", true)]
    [InlineData("verify-failure", true)]
    [InlineData("close", true)]
    [InlineData("privacy", true)]
    public async Task PendingSharedReadsCannotPublishAfterNavigationEditReselectionOrPrivateClosure(string operation, bool editOrder)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            var parent = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".net-test-artifacts"));
            Directory.CreateDirectory(parent);
            using var fixture = new NativeUxFixtureSession(parent);
            await fixture.InitializeAsync();
            var source = Source();
            var snapshot = Snapshot(source, "one", "one", "Description");
            var catalogue = new SharedSkillCatalogue(source, [snapshot]);
            var preferences = new LocalSharedSkillPreferences(fixture);
            preferences.Save([source]);
            var reader = new PendingSharedReader();
            var service = new SharedSkillDiscoveryService(preferences, reader, fixture.SharedAdmission, fixture.Audit,
                NullLogger<SharedSkillDiscoveryService>.Instance);
            using var controller = new SharedSkillSourcesWindowController(fixture.Main, service, () => true,
                NullLogger<SharedSkillSourcesWindowController>.Instance);
            SharedSkillSourcesWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SharedSkillSourcesWindow>((view, _) => window = view);
            controller.Open();
            var view = window ?? throw new InvalidOperationException("The admitted shared window did not open.");
            try
            {
                var search = view.FindControl<Button>("SearchSharedPackages")!;
                await WhenEnabled(search).WaitAsync(fixture.Token);
                view.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                view.SetCatalogue(catalogue);
                Click(view, operation is "verify" or "verify-failure" ? "VerifyRevision" : "DiscoverSource");
                await reader.Started.Task.WaitAsync(fixture.Token);
                search.IsEnabled.Should().BeFalse();
                var finished = WhenEnabled(search);
                var generation = view.CatalogueGeneration;
                var input = view.FindControl<TextBox>("SharedQuery")!;
                if (editOrder) { view.FindControl<ComboBox>("SharedOrder")!.SelectedIndex = 2; }
                else { input.Text = snapshot.Name; }
                view.CatalogueGeneration.Should().BeGreaterThan(generation);
                AssertPrivatePanesEmpty(view);
                if (operation is "verify" or "verify-failure")
                {
                    Click(view, "SearchSharedPackages");
                    view.FindControl<ComboBox>("SharedPackageSelector")!.SelectedIndex = 0;
                    view.SelectedPackage.Should().BeSameAs(snapshot);
                }
                if (operation is "close") { view.Close(); }
                if (operation is "privacy")
                {
                    fixture.Access.SetOpen(false);
                    fixture.Main.CloseForObservedPrivacyEvent("Synthetic skill digest privacy closure", hidePresentation: true);
                    await fixture.Main.PrivacyClosureTask;
                    view.IsVisible.Should().BeFalse();
                }
                if (operation is "discover-failure" or "verify-failure")
                { reader.Completion.SetException(new IOException("Synthetic pending read failed.")); }
                else { reader.Completion.SetResult(catalogue); }
                if (operation is "close" or "privacy")
                {
                    await reader.Cancelled.Task.WaitAsync(fixture.Token);
                    input.Text.Should().BeEmpty();
                    view.SelectedSource.Should().BeNull();
                    view.SelectedPackage.Should().BeNull();
                    AssertPrivatePanesEmpty(view);
                    view.FindControl<TextBlock>("SharedStatus")!.Text.Should().BeEmpty();
                }
                else
                {
                    await finished.WaitAsync(fixture.Token);
                    input.Text.Should().Be(editOrder ? string.Empty : snapshot.Name);
                    view.FindControl<ComboBox>("SharedOrder")!.SelectedIndex.Should().Be(editOrder ? 2 : 0);
                    view.FindControl<TextBlock>("SharedStatus")!.Text.Should().Be("Filters or order edited. No source read or revision recheck performed.");
                    if (operation is "discover" or "discover-failure")
                    {
                        view.SelectedPackage.Should().BeNull();
                        view.FindControl<ComboBox>("SharedPackageSelector")!.Items.Should().BeEmpty();
                        AssertPrivatePanesEmpty(view);
                    }
                }
                reader.Reads.Should().Be(1);
            }
            finally
            {
                reader.Completion.TrySetResult(catalogue);
                view.Close();
            }
        });
    }

    private static Task WhenEnabled(Button button)
    {
        if (button.IsEnabled) { return Task.CompletedTask; }
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs args)
        {
            if (button.IsEnabled)
            {
                button.PropertyChanged -= Changed;
                completion.SetResult();
            }
        }
        button.PropertyChanged += Changed;
        return completion.Task;
    }

    private sealed class PendingSharedReader : ISharedSkillSourceReader
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<SharedSkillCatalogue> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Reads { get; private set; }

        public ValueTask<SharedSkillSource> SelectAsync(string selectedRoot, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Selection is not admitted in this fixture.");

        public async ValueTask<SharedSkillCatalogue> DiscoverAsync(SharedSkillSource source, CancellationToken cancellationToken)
        {
            Reads++;
            using var registration = cancellationToken.Register(() => Cancelled.TrySetResult());
            Started.SetResult();
            var result = await Completion.Task;
            cancellationToken.ThrowIfCancellationRequested();
            return result;
        }
    }

    [WindowsFact]
    public async Task SharedSearchMapsFilteredRowsToExactObjectsWithoutReaderOrManagementCallbacks()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var calls = 0;
            SharedSkillSnapshot? verified = null;
            SharedSkillSourcesWindow? window = null;
            Task Callback() { calls++; return Task.CompletedTask; }
            Task Verify() { calls++; verified = window!.SelectedPackage; return Task.CompletedTask; }
            window = new(Callback, Callback, Callback, Verify, Callback);
            window.Show();
            try
            {
                var source = Source();
                var first = Snapshot(source, "first", "same", "first description");
                var second = Snapshot(source, "second", "same", "second description");
                var catalogue = new SharedSkillCatalogue(source, [first, second]);
                window.SetSources([source]);
                window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                window.SetCatalogue(catalogue);
                var query = window.FindControl<TextBox>("SharedQuery")!;
                var selector = window.FindControl<ComboBox>("SharedPackageSelector")!;
                window.SelectedPackage.Should().BeSameAs(catalogue.Packages[0]);
                query.Text = "SECOND DESCRIPTION";
                window.FindControl<ComboBox>("SharedFilter")!.SelectedIndex = 2;
                window.SelectedPackage.Should().BeNull();
                Click(window, "SearchSharedPackages");
                calls.Should().Be(0);
                selector.Items.Should().ContainSingle();
                selector.Items.Cast<string>().Single().Should().Contain("second\\\\SKILL.md");
                window.SelectedPackage.Should().BeNull();
                AssertPrivatePanesEmpty(window);
                selector.SelectedIndex = 0;
                window.SelectedPackage.Should().BeSameAs(catalogue.Packages[1]);
                window.FindControl<TextBox>("SharedSource")!.Text.Should().Be(second.Text);
                window.FindControl<TextBlock>("SharedIdentity")!.Text.Should().Contain("second\\\\SKILL.md");
                Click(window, "VerifyRevision");
                calls.Should().Be(1);
                verified.Should().BeSameAs(catalogue.Packages[1]);
                query.Text = "same";
                Click(window, "SearchSharedPackages");
                selector.SelectedIndex.Should().Be(-1);
                selector.SelectedIndex = 1;
                Click(window, "SearchSharedPackages");
                window.SelectedPackage.Should().BeSameAs(catalogue.Packages[1]);
                window.FindControl<ComboBox>("SharedFilter")!.SelectedIndex = 1;
                Click(window, "SearchSharedPackages");
                window.SelectedPackage.Should().BeNull();
                AssertPrivatePanesEmpty(window);
                Click(window, "ClearSharedSearch");
                window.SelectedPackage.Should().BeNull();
                selector.Items.Should().HaveCount(2);
                calls.Should().Be(1);
                window.FindControl<ComboBox>("SharedFilter")!.SelectedIndex.Should().Be(0);
                window.FindControl<ComboBox>("SharedOrder")!.SelectedIndex.Should().Be(0);
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task SharedDefaultShowsAllCompatibilityStatesAndCompleteBoundedLabelsWithBeyondFirstMatches()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var source = Source();
            var packages = Enumerable.Range(0, SharedSkillCatalogue.MaximumPackages - 1).Select(index =>
                Snapshot(source, "path" + index.ToString(CultureInfo.InvariantCulture),
                    "name" + index.ToString(CultureInfo.InvariantCulture) + new string('a', 58),
                    new string('界', 1024), index == 0 ? "run.exe" : "Private body")).ToList();
            packages.Add(SharedSkillSnapshot.Parse(source.Id, "unknown\\SKILL.md", [0xff], false));
            var catalogue = new SharedSkillCatalogue(source, packages);
            var window = SharedWindow();
            window.Show();
            try
            {
                window.SetSources([source]);
                window.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                window.SetCatalogue(catalogue);
                var selector = window.FindControl<ComboBox>("SharedPackageSelector")!;
                selector.Items.Should().HaveCount(SharedSkillCatalogue.MaximumPackages);
                var labels = selector.Items.Cast<string>().ToArray();
                labels[0].Should().Contain("instruction-incompatible; invocation unavailable");
                labels[1].Should().Contain("instruction-compatible; invocation unavailable");
                labels[^1].Should().Contain("declared name unavailable").And.Contain("instruction-incompatible");
                for (var index = 0; index < packages.Count; index++)
                {
                    labels[index].Should().Contain(JsonSerializer.Serialize(packages[index].SourceQualifiedIdentity));
                    labels[index].Should().Contain(JsonSerializer.Serialize(packages[index].RelativeFile));
                    if (packages[index].Name is { } name) { labels[index].Should().Contain(name); }
                }
                window.FindControl<TextBox>("SharedQuery")!.Text = packages[^2].Name!.ToUpperInvariant();
                Click(window, "SearchSharedPackages");
                selector.Items.Should().ContainSingle();
                window.SelectedPackage.Should().BeNull();
                selector.SelectedIndex = 0;
                window.SelectedPackage.Should().BeSameAs(packages[^2]);
                window.FindControl<TextBox>("SharedSource")!.Text.Should().Be(packages[^2].Text);
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task InvalidQueriesClearResultsAndNeverDefaultToAllAndCloseRetiresEveryPrivateField()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var source = Source();
            var shared = SharedWindow();
            shared.Show();
            try
            {
                shared.SetSources([source]);
                shared.FindControl<ComboBox>("SourceSelector")!.SelectedIndex = 0;
                var catalogue = new SharedSkillCatalogue(source, [Snapshot(source, "one", "one", "Description")]);
                foreach (var query in new[] { new string('a', 257), new string('界', 171), "\u202e", new string('\ud800', 1), "\n" })
                {
                    shared.SetCatalogue(catalogue);
                    shared.FindControl<TextBox>("SharedQuery")!.Text = query;
                    Click(shared, "SearchSharedPackages");
                    shared.FindControl<ComboBox>("SharedPackageSelector")!.Items.Should().BeEmpty();
                    shared.FindControl<TextBox>("SharedQuery")!.Text.Should().Be(query);
                    shared.FindControl<TextBlock>("SharedSearchStatus")!.Text.Should()
                        .Be("The catalogue search was rejected. No results or selection were shown. Check the displayed search format and filter choices, then choose Search.");
                    AssertPrivatePanesEmpty(shared);
                }
            }
            finally { shared.Close(); }
            shared.FindControl<TextBox>("SharedQuery")!.Text.Should().BeEmpty();
            shared.SelectedSource.Should().BeNull();
            shared.SelectedPackage.Should().BeNull();
            Click(shared, "SearchSharedPackages");
            shared.FindControl<TextBlock>("SharedSearchStatus")!.Text.Should().BeEmpty();
        });
    }

    [WindowsFact]
    public async Task SourceReplacementRefreshAndWithdrawalClearQueryFilterResultsAndSelection()
    {
        await HeadlessSession.RunAsync(() =>
        {
            var first = Source();
            var replacement = new SharedSkillSource(Guid.NewGuid(), first.ProfileRelativeRoot, first.DirectoryIdentity);
            var window = SharedWindow();
            window.Show();
            try
            {
                window.SetSources([first]);
                var sourceSelector = window.FindControl<ComboBox>("SourceSelector")!;
                sourceSelector.SelectedIndex = 0;
                var old = new SharedSkillCatalogue(first, [Snapshot(first, "one", "one", "Description")]);
                window.SetCatalogue(old);
                window.FindControl<TextBox>("SharedQuery")!.Text = "one";
                window.FindControl<ComboBox>("SharedFilter")!.SelectedIndex = 1;
                Click(window, "SearchSharedPackages");
                var generation = window.CatalogueGeneration;
                sourceSelector.SelectedIndex = -1;
                sourceSelector.SelectedIndex = 0;
                window.CatalogueGeneration.Should().BeGreaterThan(generation);
                AssertReset(window);
                window.SetCatalogue(old);
                window.SetSources([replacement]);
                sourceSelector.SelectedIndex = 0;
                AssertReset(window);
                ((Action)(() => window.SetCatalogue(old))).Should().Throw<InvalidOperationException>();
                var newCatalogue = new SharedSkillCatalogue(replacement, [Snapshot(replacement, "one", "one", "New description")]);
                window.SetCatalogue(newCatalogue);
                window.SelectedPackage!.SourceId.Should().Be(replacement.Id);
                window.ClearCatalogue();
                AssertReset(window);
                window.SetSources([]);
                window.SelectedSource.Should().BeNull();
                ((Action)(() => window.SetCatalogue(newCatalogue))).Should().Throw<InvalidOperationException>();
                Click(window, "SearchSharedPackages");
                window.FindControl<TextBlock>("SharedSearchStatus")!.Text.Should()
                    .Be("No current catalogue is available for inspection. Choose List selected source for the selected registered source first.");
                AssertReset(window);
            }
            finally { window.Close(); }
        });
    }

    private static void Click(Window window, string name) =>
        Find<Button>(window, name)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static T? Find<T>(Window window, string name) where T : Control => window switch
    {
        SharedSkillSourcesWindow shared => shared.FindControl<T>(name),
        _ => window.FindControl<T>(name),
    };

    private static SharedSkillSourcesWindow SharedWindow() => new(
        static () => Task.CompletedTask, static () => Task.CompletedTask, static () => Task.CompletedTask,
        static () => Task.CompletedTask, static () => Task.CompletedTask);

    private static SharedSkillSource Source() => new(Guid.NewGuid(), ".agents\\skills", new string('a', 48));

    private static SharedSkillSnapshot Snapshot(SharedSkillSource source, string path, string name, string description, string body = "Private body") =>
        SharedSkillSnapshot.Parse(source.Id, path + "\\SKILL.md",
            Encoding.UTF8.GetBytes($"---\nname: {name}\nversion: 1.0.0\ndescription: {description}\n---\n{body}"), false);

    private static void AssertPrivatePanesEmpty(SharedSkillSourcesWindow window)
    {
        window.FindControl<TextBox>("SharedSource")!.Text.Should().BeEmpty();
        window.FindControl<TextBox>("UninspectedEntries")!.Text.Should().BeEmpty();
        window.FindControl<TextBlock>("SharedIdentity")!.Text.Should().BeEmpty();
        window.FindControl<Expander>("UninspectedDisclosure")!.IsVisible.Should().BeFalse();
    }

    private static void AssertReset(SharedSkillSourcesWindow window)
    {
        window.SelectedPackage.Should().BeNull();
        window.FindControl<TextBox>("SharedQuery")!.Text.Should().BeEmpty();
        window.FindControl<ComboBox>("SharedFilter")!.SelectedIndex.Should().Be(0);
        window.FindControl<ComboBox>("SharedPackageSelector")!.Items.Should().BeEmpty();
        AssertPrivatePanesEmpty(window);
    }
}
