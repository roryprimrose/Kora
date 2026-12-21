using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Hosting;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

public sealed partial class EvidencePresentationTests
{
    private static readonly string[] EvidenceSearchInputs = ["SearchText", "ScopeSearch"];
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task SearchableScopeStagesChoicesUntilExplicitCommitAndEscapeCancels(bool dark) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var first = ScopeEntry(1, "Project planning");
            var second = ScopeEntry(2, "Project planning");
            var done = ScopeEntry(3, "Finished project");
            done = new(new(done.Authority.SessionId, done.Authority.Generation, false), done.Metadata);
            var store = new ScopeStore();
            store.Completion.SetResult(new([first, second, done], null));
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var service = new SessionWorkspaceService(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance);
            var reader = new Reader(EvidenceSource.Log);
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => access.CanInspect,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log, accessRevision: () => access.ControlRevision);
            model.BindScopes(service);
            var window = new EvidenceWindow(model) { Width = 1100, Height = 900,
                RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light };
            window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Kora/"))
            { Source = new Uri("avares://Kora/Assets/ThemeResources.axaml") });
            window.Show();
            try
            {
                var toggle = window.FindControl<ToggleButton>("ScopeChoice")!;
                var popup = window.FindControl<Popup>("ScopePopup")!;
                var search = window.FindControl<TextBox>("ScopeSearch")!;
                var options = window.FindControl<ListBox>("ScopeOptions")!;
                var selected = model.SelectedScope;
                var revision = model.FilterRevision;
                toggle.Focus(NavigationMethod.Tab).Should().BeTrue();
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                await window.View.ScopePickerOperation;
                window.UpdateLayout();
                popup.IsOpen.Should().BeTrue();
                search.IsEffectivelyVisible.Should().BeTrue();
                search.IsFocused.Should().BeTrue();
                search.Text = "Project planning";
                window.UpdateLayout();
                model.ScopeChoices.Count(choice => choice.Session is not null).Should().Be(2);
                model.ScopeChoices.Should().Contain(choice => choice.Application);
                model.ScopeChoices.Should().Contain(choice => choice.Session == null && !choice.Application && !choice.IsHeading);
                model.SelectedScope.Should().BeSameAs(selected);
                model.FilterRevision.Should().Be(revision);
                reader.Calls.Should().Be(0);
                window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
                options.SelectedItem.Should().BeOfType<EvidenceViewModel.ScopeChoice>().Which.Session.Should().Be(first.Authority.SessionId);
                model.SelectedScope.Should().BeSameAs(selected);
                window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
                popup.IsOpen.Should().BeFalse();
                window.IsVisible.Should().BeTrue("Escape cancels the popup, not the evidence window");
                model.SelectedScope.Should().BeSameAs(selected);
                model.ScopeSearch.Should().BeEmpty();
                toggle.IsFocused.Should().BeTrue();
                toggle.IsChecked = true;
                await window.View.ScopePickerOperation;
                window.UpdateLayout();
                search.Text = "Project planning";
                window.UpdateLayout();
                var exactSecond = model.ScopeChoices.Single(choice => choice.Session == second.Authority.SessionId);
                options.SelectedItem = exactSecond;
                options.ContainerFromItem(exactSecond)!.Focus(NavigationMethod.Directional).Should().BeTrue();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                model.SelectedScope.Session.Should().Be(second.Authority.SessionId);
                model.SessionFilter.Should().Be(second.Authority.SessionId.Value.ToString("D"));
                model.SelectedScope.Session.Should().NotBe(first.Authority.SessionId);
                popup.IsOpen.Should().BeFalse();
                reader.Calls.Should().Be(0, "selection schedules the existing debounce, not an inline read");
                store.Reads.Should().Be(1);
                toggle.IsChecked = true;
                await window.View.ScopePickerOperation;
                window.UpdateLayout();
                var application = model.ScopeChoices.Single(choice => choice.Application);
                var row = options.ContainerFromItem(application)!;
                var popupRoot = TopLevel.GetTopLevel(options)!;
                popupRoot.UpdateLayout();
                using (popupRoot.CaptureRenderedFrame()) { }
                popup.IsOpen.Should().BeTrue("the choice popup is still current at pointer commit");
                var point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), popupRoot)!.Value;
                ((popupRoot.InputHitTest(point) as Visual)?.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault())
                    .Should().BeSameAs(row, "the native pointer targets the intended choice");
                object? releaseSource = null;
                var scrollPresenter = options.GetVisualDescendants().OfType<ScrollContentPresenter>().Single();
                popupRoot.AddHandler(InputElement.PointerPressedEvent, (_, args) =>
                    args.Pointer.Capture(scrollPresenter), RoutingStrategies.Bubble, handledEventsToo: true);
                popupRoot.AddHandler(InputElement.PointerReleasedEvent, (_, args) =>
                    releaseSource = args.Source, RoutingStrategies.Tunnel, handledEventsToo: true);
                popupRoot.MouseMove(point);
                popupRoot.MouseDown(point, MouseButton.Left);
                popup.IsOpen.Should().BeTrue("pressing inside the choice does not dismiss the popup");
                popupRoot.MouseUp(point, MouseButton.Left);
                releaseSource.Should().BeSameAs(scrollPresenter);
                model.SelectedScope.Should().BeSameAs(application);
                model.ApplicationOnly.Should().BeTrue();
                model.SessionFilter.Should().BeEmpty();
                popup.IsOpen.Should().BeFalse();
                toggle.IsChecked = true;
                await window.View.ScopePickerOperation;
                window.UpdateLayout();
                popupRoot = TopLevel.GetTopLevel(options)!;
                popupRoot.UpdateLayout();
                using (popupRoot.CaptureRenderedFrame()) { }
                row = options.ContainerFromItem(application)!;
                point = row.TranslatePoint(new Point(row.Bounds.Width / 2, row.Bounds.Height / 2), popupRoot)!.Value;
                popupRoot.MouseMove(point);
                popupRoot.MouseDown(point, MouseButton.Left);
                popupRoot.MouseMove(new Point(4, 4));
                popupRoot.MouseUp(new Point(4, 4), MouseButton.Left);
                model.SelectedScope.Should().BeSameAs(application, "releasing outside the pressed choice cancels selection");
                popup.IsOpen.Should().BeTrue();
            }
            finally { window.Close(); }
        });

    [Theory]
    [InlineData("privacy")]
    [InlineData("revision")]
    [InlineData("inventory")]
    [InlineData("hide")]
    public Task OpenScopeRejectsRetiredNamesAndNeverCommitsAStaleChoice(string retirement) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var entry = ScopeEntry(1, "Private project");
            var store = new ScopeStore();
            store.Completion.SetResult(new([entry], null));
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(new Reader(EvidenceSource.Log)),
                () => access.CanInspect, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log,
                accessRevision: () => access.ControlRevision);
            model.BindScopes(new(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance));
            var window = new EvidenceWindow(model) { Height = 900 };
            window.Show();
            try
            {
                var toggle = window.FindControl<ToggleButton>("ScopeChoice")!;
                toggle.IsChecked = true;
                await window.View.ScopePickerOperation;
                window.UpdateLayout();
                var popup = window.FindControl<Popup>("ScopePopup")!;
                popup.IsOpen.Should().BeTrue();
                var stale = model.ScopeChoices.Single(choice => choice.Session is not null);
                switch (retirement)
                {
                    case "privacy": access.CanInspect = false; model.EnsurePresentationAdmission(); break;
                    case "revision": access.ControlRevision++; model.RefreshPresentationAdmission(); break;
                    case "inventory": store.NotifyChanged(); Dispatcher.UIThread.RunJobs(); break;
                    case "hide": window.Hide(); break;
                }
                popup.IsOpen.Should().BeFalse();
                model.TryChooseScope(stale).Should().BeFalse();
                model.SelectedScope.Session.Should().BeNull();
                model.SessionFilter.Should().BeEmpty();
                (TopLevel.GetTopLevel(window.FindControl<TextBox>("ScopeSearch")!)?.IsVisible).Should().NotBeTrue();
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task ScopePopupExplainsLoadingNoMatchesAndContinuationWithoutRequeryingEvidence() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var store = new ScopeStore();
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            var reader = new Reader(EvidenceSource.Log);
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(reader), () => true,
                NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            model.BindScopes(new(store, new(f.Tasks), access, NullLogger<SessionWorkspaceService>.Instance));
            var window = new EvidenceWindow(model);
            window.Show();
            try
            {
                window.FindControl<ToggleButton>("ScopeChoice")!.IsChecked = true;
                window.UpdateLayout();
                model.ScopeChoicesStatus.Should().Be("Loading session choices...");
                window.FindControl<Button>("MoreScopes")!.IsEnabled.Should().BeFalse();
                var entry = ScopeEntry(1, "First page");
                store.Completion.SetResult(new([entry], entry.Authority.SessionId.Value));
                await window.View.ScopePickerOperation;
                window.FindControl<TextBox>("ScopeSearch")!.Text = "Later project";
                model.ScopeChoicesStatus.Should().Contain("No matching sessions loaded").And.Contain("Load more sessions");
                var selected = model.SelectedScope;
                store.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
                var later = ScopeEntry(2, "Later project");
                window.FindControl<Button>("MoreScopes")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                store.Completion.SetResult(new([later], null));
                await window.View.ScopePickerOperation;
                model.ScopeChoices.Single(choice => choice.Session is not null).Session.Should().Be(later.Authority.SessionId);
                model.SelectedScope.Should().BeSameAs(selected);
                model.ScopeChoicesStatus.Should().BeEmpty();
                window.FindControl<TextBox>("ScopeSearch")!.Text = "Absent";
                model.ScopeChoicesStatus.Should().Contain("No matching sessions. Clear Search sessions");
                model.HasScopeLoadAction.Should().BeFalse();
                reader.Calls.Should().Be(0);
            }
            finally { window.Close(); }
        });

    [Fact]
    public Task BothEvidenceSearchInputsBlockClipboardGesturesIncludingInsideTheOpenPopup() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var listener = WindowsDailyEvidenceReaderTests.Listen();
            var model = new EvidenceViewModel(WindowsDailyEvidenceReaderTests.Service(new Reader(EvidenceSource.Log)),
                () => true, NullLogger<EvidenceViewModel>.Instance, initialSource: EvidenceSource.Log);
            var window = new EvidenceWindow(model);
            window.Show();
            try
            {
                window.FindControl<ToggleButton>("ScopeChoice")!.IsChecked = true;
                await window.View.ScopePickerOperation;
                foreach (var name in EvidenceSearchInputs)
                {
                    var input = window.FindControl<TextBox>(name)!;
                    input.ContextMenu.Should().BeNull();
                    input.ContextFlyout.Should().BeNull();
                    foreach (var (key, modifiers) in new[] { (Key.C, KeyModifiers.Control), (Key.X, KeyModifiers.Control),
                        (Key.Insert, KeyModifiers.Control), (Key.Delete, KeyModifiers.Shift) })
                    {
                        var gesture = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
                        input.RaiseEvent(gesture);
                        gesture.Handled.Should().BeTrue();
                    }
                    var copy = new RoutedEventArgs(TextBox.CopyingToClipboardEvent);
                    input.RaiseEvent(copy);
                    copy.Handled.Should().BeTrue();
                    var cut = new RoutedEventArgs(TextBox.CuttingToClipboardEvent);
                    input.RaiseEvent(cut);
                    cut.Handled.Should().BeTrue();
                }
            }
            finally { window.Close(); }
        });
}
