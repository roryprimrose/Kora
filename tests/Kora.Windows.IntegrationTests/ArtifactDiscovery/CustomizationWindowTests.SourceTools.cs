using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Presentation;
using Kora.Application.Voice;
using Kora.Controls;
using Kora.Core.Artifacts;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Core.Skills;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.ArtifactDiscovery;

// Find, Go to line, the size line and dictation in the source box, and Run for a selected built-in skill.
public sealed partial class CustomizationWindowTests
{
    [Fact]
    public Task FindSelectsExactMatchesInTheShownTextAndClearsWhenTheTextOrItemChanges() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var path = await host.Write(CustomizationKind.Instruction, "example",
                OwnedHost.Text(CustomizationKind.Instruction, "example", "alpha beta alpha\nAlpha alpha"));
            await host.Write(CustomizationKind.Instruction, "other", OwnedHost.Text(CustomizationKind.Instruction, "other", "Other"));
            var saved = File.ReadAllBytes(path);
            await host.Run("instructions edit example");
            var window = host.Window!;
            var view = window.View;
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var text = window.Editor.Text!;
            var first = text.IndexOf("alpha", StringComparison.Ordinal);

            window.Editor.Focus().Should().BeTrue();
            window.KeyPress(Key.F, RawInputModifiers.Control, PhysicalKey.F, null);
            view.BufferFindQuery.IsFocused.Should().BeTrue("Ctrl+F moves to Find");
            view.BufferFindQuery.Text = "alpha";
            view.BufferFindFirst.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("Match 1 of 3.", "Find matches capital letters exactly");
            window.Editor.SelectionStart.Should().Be(first);
            window.Editor.SelectedText.Should().Be("alpha");
            view.BufferFindNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("Match 2 of 3.");
            view.BufferFindNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("Match 3 of 3.");
            view.BufferFindNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("No more matches after match 3 of 3.");
            view.BufferFindPrevious.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("Match 2 of 3.");

            window.Editor.Text += "\nalpha";
            view.BufferFindNext.IsEnabled.Should().BeFalse("a result is only for the text it searched");
            view.BufferFindOutcome.Text.Should().BeNullOrEmpty();
            view.BufferFindQuery.Text = "missing";
            view.BufferFindFirst.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("No matches.");
            view.BufferFindQuery.Text = "two\nlines";
            view.BufferFindFirst.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("Enter some text to find, on one line.");
            view.BufferFindClear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindQuery.Text.Should().BeEmpty();
            view.BufferFindOutcome.Text.Should().BeNullOrEmpty();

            view.BufferFindQuery.Text = "alpha";
            view.BufferFindFirst.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.BufferFindOutcome.Text.Should().Be("Match 1 of 4.");
            var switching = host.Run("instructions edit other");
            var unsaved = await host.NextDialog();
            unsaved.Title.Should().Be("Unsaved customization");
            Click(unsaved, "Discard");
            await switching;
            window.View.ShownSource!.Name.Should().Be("other");
            view.BufferFindQuery.Text.Should().BeEmpty("Find is cleared when another item is shown");
            view.BufferFindNext.IsEnabled.Should().BeFalse();
            File.ReadAllBytes(path).Should().Equal(saved, "Find never saves");
        });

    [Fact]
    public Task GoToLineMovesTheCursorInTheShownTextAndEndsWhenTheTextChanges() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            await host.Write(CustomizationKind.Instruction, "example", OwnedHost.Text(CustomizationKind.Instruction, "example", "One\nTwo"));
            await host.Run("instructions edit example");
            var window = host.Window!;
            var view = window.View;
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var text = window.Editor.Text!;
            var lines = text.Split('\n').Length;

            window.Editor.Focus().Should().BeTrue();
            window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, null);
            view.IsGoToLineOpen.Should().BeTrue(window.Status.Text);
            view.LineInput.IsFocused.Should().BeTrue();
            view.LineStatus.Text.Should().Be($"This file has {lines} lines.");
            view.LineInput.Text = "0";
            view.LineGo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.LineStatus.Text.Should().Be($"Enter a whole number from 1 to {lines}.");
            view.LineInput.Text = "2";
            view.LineGo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.IsGoToLineOpen.Should().BeFalse();
            window.Editor.CaretIndex.Should().Be(text.IndexOf('\n', StringComparison.Ordinal) + 1);
            window.Editor.Text.Should().Be(text, "moving the cursor changes nothing");

            view.GoToLineButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.IsGoToLineOpen.Should().BeTrue();
            var go = view.LineGo;
            window.Editor.Text += "\nThree";
            view.LineStatus.Text.Should().Be("The file changed. Choose Go to line again.");
            view.LineInput.Text = "1";
            go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.Status.Text.Should().Be("That Go to line request has ended. Choose Go to line again.");
            view.LineCancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.IsGoToLineOpen.Should().BeFalse();
        });

    [Fact]
    public Task SizeLineShowsTheSavedSizeOfTheShownTextAndWhenItIsTooLargeToSave() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            await host.Write(CustomizationKind.Instruction, "example", OwnedHost.Text(CustomizationKind.Instruction, "example", "Body"));
            await host.Run("instructions edit example");
            var window = host.Window!;
            var status = window.View.SourceSizeStatus;
            static string Bytes(int value) => value.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
            var maximum = Bytes(ArtifactDefinition.MaximumContentLength);
            status.IsVisible.Should().BeTrue();
            status.Text.Should().Be($"{Bytes(ArtifactFileDocument.MeasureSourceBuffer(window.Editor.Text!).Utf8Bytes!.Value)} of {maximum} bytes.");
            window.Editor.Text = "é";
            status.Text.Should().Be($"2 of {maximum} bytes.");
            window.Editor.Text = new string('x', ArtifactDefinition.MaximumContentLength + 1);
            status.Text.Should().Be($"Too large to save: {Bytes(ArtifactDefinition.MaximumContentLength + 1)} bytes. Files can be up to {maximum} bytes.");
            window.Editor.Text = "\ud800";
            status.Text.Should().Be("Size unknown: the text contains a character that can't be saved.");
            window.Editor.Text = string.Empty;
            status.Text.Should().BeEmpty();
        });

    [Theory]
    [InlineData("insert")]
    [InlineData("replace")]
    [InlineData("save")]
    [InlineData("cancel")]
    [InlineData("draft")]
    [InlineData("source")]
    [InlineData("metadata")]
    [InlineData("privacy")]
    public Task DictationInsertsReviewedTextIntoTheShownTextOnlyAndSavingStaysSeparate(string boundary) =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession(syntheticVoice: true);
            await f.InitializeAsync(null, callState: new ClearCallState());
            f.Main.BindVoiceOwnershipGate(static () => true);
            await f.Main.SetVoiceConsentAsync(true);
            var service = f.Main.BindComposerDictation(NullLogger<ComposerDictationService>.Instance);
            await using var host = OwnedHost.Create(f, service);
            const string initial = "---\r\nkora-format: 1\r\nname: example\r\ndescription: Frozen metadata\r\n---\r\nBefore SELECT After\r\n";
            var path = await host.Write(CustomizationKind.Instruction, "example", initial);
            await host.Run("instructions edit example");
            var window = host.Window!;
            window.Editor.Text.Should().Be(initial);
            window.Activate();
            Dispatcher.UIThread.RunJobs();
            var start = initial.IndexOf("SELECT", StringComparison.Ordinal);
            window.Editor.CaretIndex = boundary is "metadata" ? 0 : start;
            window.Editor.SelectionStart = boundary is "metadata" ? 0 : start;
            window.Editor.SelectionEnd = boundary is "metadata" ? 0 : boundary is "replace" ? start + 6 : start;
            var hold = window.GetVisualDescendants().OfType<Button>().Single(button => button.Name is "DictateBody");
            hold.Focus().Should().BeTrue();
            window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            var dictation = window.View.BodyDictation!;
            if (boundary is "metadata")
            {
                var attempt = () => dictation.Operation;
                await attempt.Should().ThrowAsync<InvalidOperationException>();
                f.Voice.StartCalls.Should().Be(0, "the settings at the top of the file aren't dictated into");
                window.Editor.Text.Should().Be(initial);
                return;
            }
            await dictation.Operation;
            service.IsActive.Should().BeTrue(window.Status.Text);
            const string literal = "Kora, stop listening; save; enable";
            var late = f.Voice.QueueLiteralTranscript(literal);
            switch (boundary)
            {
                case "draft": window.Editor.Text += "INDEPENDENT"; break;
                case "source":
                    await File.WriteAllBytesAsync(path, ArtifactFileDocument.Encode(initial + "EXTERNAL", true), f.Token); break;
                case "privacy": f.Main.CloseForObservedPrivacyEvent("Synthetic dictation closure", hidePresentation: true); break;
            }
            late();
            if (boundary is not "privacy") { window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " "); }
            await dictation.Operation;
            Dispatcher.UIThread.RunJobs();
            var accepted = boundary is "insert" or "replace" or "save";
            if (accepted || boundary is "cancel")
            {
                service.HasReview.Should().BeTrue();
                window.Editor.Text.Should().Be(initial, "nothing is inserted before you choose to");
                window.GetVisualDescendants().OfType<Button>()
                    .Single(button => string.Equals(button.Name, accepted ? "AcceptDictation" : "CancelDictation", StringComparison.Ordinal))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await dictation.Operation;
            }
            await dictation.CancelAndRelease();
            late();
            var expected = boundary is "replace" ? initial[..start] + literal + initial[(start + 6)..]
                : accepted ? initial[..start] + literal + initial[start..]
                : boundary is "draft" ? initial + "INDEPENDENT"
                : boundary is "privacy" ? string.Empty : initial;
            window.Editor.Text.Should().Be(expected);
            if (boundary is "source") { window.Status.Text.Should().StartWith("Dictation stopped because the file changed"); }
            service.IsActive.Should().BeFalse();
            f.Main.IsVoiceEnabled.Should().Be(boundary is not "privacy", "dictated words are text, never commands");
            (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(
                ArtifactFileDocument.Encode(boundary is "source" ? initial + "EXTERNAL" : initial, true), "dictation never saves");
            if (boundary is "save")
            {
                await host.Save();
                (await File.ReadAllBytesAsync(path, f.Token)).Should().Equal(ArtifactFileDocument.Encode(expected, true));
            }
        });

    [Fact]
    public Task DisabledSkillStillLinksToItsSavedPermissionsWithoutStartingOrReplayingWork() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var runs = 0;
            var links = new List<CustomizationSource>();
            host.Controller.BindBundledExecution(_ => runs++, _ => runs++);
            host.Controller.OpenSavedPermissions = links.Add;
            var package = Kora.Definitions.Skills.EmbeddedSkillCatalogue.Load().Packages.First();
            (await host.Controller.OpenBuiltInSkillAsync(package.Manifest.Id, static () => true)).Should().BeTrue();
            var window = host.Window!;
            var original = window.View.ShownSource!;
            var pending = host.Controller.CaptureBuiltInUse(package);
            pending().Should().BeTrue();
            await host.SetSwitch(original.Name, false);
            pending().Should().BeFalse();
            var disabled = host.Controller.CaptureBuiltInUse(package);
            disabled().Should().BeFalse();
            window.View.IsBuiltInSkillRunVisible.Should().BeFalse();
            window.View.RunBuiltInSkill.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.View.RunBuiltInSkillAgain.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ChooseItemAction(window, "Saved permissions");
            await host.Controller.WaitForOperation();
            links.Should().ContainSingle().Which.Should().BeSameAs(original);
            host.Management.IsDisabled(original).Should().BeTrue();
            await host.SetSwitch(original.Name, true);
            window.View.IsBuiltInSkillRunVisible.Should().BeTrue();
            pending().Should().BeFalse("a switch cycle retires an earlier review");
            disabled().Should().BeFalse();
            runs.Should().Be(0);
            host.Controller.CaptureBuiltInUse(package)().Should().BeTrue();
            window.View.RunBuiltInSkill.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            runs.Should().Be(1, "only an explicit fresh request can run");
            host.OwnsHost = false;
            ChooseItemAction(window, "Saved permissions");
            await host.Controller.WaitForOperation();
            links.Should().ContainSingle();
        });

    [Fact]
    public Task BuiltInSkillShowsRunAndRunAgainAndAWarningLinkWhenPowerShellIsNotReady() =>
        HeadlessSession.RunAsync(async () =>
        {
            using var f = OwnedSession();
            await f.InitializeAsync();
            await using var host = OwnedHost.Create(f);
            var runs = new List<(string Id, bool LastSession)>();
            host.Controller.BindBundledExecution(package => runs.Add((package.Manifest.Id, false)),
                package => runs.Add((package.Manifest.Id, true)));
            var readiness = new SkillReadinessNavigation();
            f.Main.BindSettingsSectionNavigation(readiness);
            var package = Kora.Definitions.Skills.EmbeddedSkillCatalogue.Load().Packages.First();
            (await host.Controller.OpenBuiltInSkillAsync(package.Manifest.Id, static () => true)).Should().BeTrue();
            var window = host.Window!;
            var view = window.View;
            window.Kind.Should().Be(CustomizationKind.Skill);
            window.View.ShownSource!.Id.Should().Be(package.Manifest.Id);
            host.Controller.IsReviewing(package).Should().BeTrue();
            view.IsBuiltInSkillRunVisible.Should().BeTrue();
            view.RunBuiltInSkillAgain.IsEnabled.Should().BeFalse("there is no last session yet");
            host.Controller.SetControlSessionAvailable(true);
            view.RunBuiltInSkillAgain.IsEnabled.Should().BeTrue();
            view.RunBuiltInSkill.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await host.Controller.WaitForOperation();
            view.RunBuiltInSkillAgain.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await host.Controller.WaitForOperation();
            runs.Should().Equal((package.Manifest.Id, false), (package.Manifest.Id, true));
            package.Manifest.Runtime.Should().StartWith("powershell");
            f.Main.PowerShellDependency?.Readiness.Should().NotBe(DependencyReadiness.Ready);
            view.IsPowerShellWarningVisible.Should().BeTrue();
            await ActivateEditor(window);
            var readinessLink = window.GetVisualDescendants().OfType<HyperlinkButton>()
                .Single(link => link.Content is TextBlock { Text: "Open Readiness" });
            AutomationProperties.GetName(readinessLink).Should().Be("Open Readiness");
            readinessLink.IsEnabled.Should().BeTrue();
            var feedback = readinessLink.Parent.Should().BeOfType<FeedbackActionsView>().Subject;
            readinessLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await feedback.WhenIdleAsync();
            readiness.Filters.Should().ContainSingle("the link opens Settings at Readiness, where PowerShell is set up")
                .Which.Should().Be("settings.readiness");
            runs.Should().HaveCount(2, "opening Readiness runs nothing");

            await host.Run("add a skill named example");
            view.IsBuiltInSkillRunVisible.Should().BeFalse("Run is only for built-in skills");
            view.IsPowerShellWarningVisible.Should().BeFalse();
            feedback.Feedback.Should().BeNull("changing the selected source retires its Settings action");
            readinessLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await feedback.WhenIdleAsync();
            readiness.Filters.Should().ContainSingle("the retired warning cannot open Readiness for another source")
                .Which.Should().Be("settings.readiness");
            runs.Should().HaveCount(2, "the retired warning never runs a skill");
            host.Controller.IsReviewing(package).Should().BeFalse();
        });

    private sealed class SkillReadinessNavigation : ISettingsSectionNavigation
    {
        internal List<string> Filters { get; } = [];
        public Func<bool> CaptureLifetime() => static () => true;
        public void Navigate(SettingsSection section, Func<bool> admitted) =>
            Assert.Fail("The warning must navigate through its exact Settings filter.");
        public void ShowFilter(string query, Func<bool> admitted)
        {
            admitted().Should().BeTrue();
            Filters.Add(query);
        }
    }

    private sealed class ClearCallState : Kora.Core.Communication.ICallStateService
    {
        public event EventHandler<Kora.Core.Communication.CallStateChangedEventArgs>? StateChanged { add { } remove { } }
        public Kora.Core.Communication.CallState CurrentState => Kora.Core.Communication.CallState.Clear;
    }
}
