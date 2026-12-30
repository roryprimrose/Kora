using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Core.Conversation;

namespace Kora.Windows.IntegrationTests;

public sealed partial class AdaptiveInteractionTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task HidingDetailsRevealsTheExactMessageAmongIdenticalMessagesWithoutExecuting(int index)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            for (var message = 0; message < 2; message++)
            {
                f.Model.ComposerBody = "identical message titles and bodies";
                await f.Model.SubmitConversationAsync();
            }
            await f.Model.ReadConversationAsync();
            Dispatcher.UIThread.RunJobs();
            var original = f.Model.ConversationMessages[index];
            f.Model.ComposerBody = "keep independent unsent input";
            await f.Model.OpenConversationDetailAsync(original);
            f.Window!.UpdateLayout();
            var view = f.Window.SessionView;
            var reader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            var search = reader.FindControl<TextBox>("SearchInput")!;
            search.Text = "message";
            reader.FindControl<Button>("FirstMatch")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var calls = f.Admission.Calls;
            view.FindControl<TabControl>("ConversationTabs")!.SelectedIndex = 1;
            f.Window.FindControl<Button>("HideSessionDetails")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            ConversationOrigin(view, original).IsFocused.Should().BeTrue();
            view.DetailsVisible.Should().BeFalse();
            search.Text.Should().BeNullOrEmpty();
            reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();
            f.Model.ComposerBody.Should().Be("keep independent unsent input");
            f.Model.SelectedSessionRecord.Should().Be(f.Conversation);
            f.Model.ConversationMessages.Should().HaveCount(2);
            f.Admission.Calls.Should().Be(calls, "return navigation cannot rerun or submit a message");
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HideReturnsToTheExactOriginAndRetiredReturnCannotNavigateAnotherSession(bool typed)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "original source";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            Dispatcher.UIThread.RunJobs();
            var original = f.Model.ConversationMessages.Single();
            await f.Model.OpenConversationDetailAsync(original);
            f.Window!.UpdateLayout();
            var view = f.Window.SessionView;
            var reader = view.GetVisualDescendants().OfType<DetailContentView>().Single();
            var hide = f.Window.FindControl<Button>("HideSessionDetails")!;
            if (typed) { await f.Run("hide details"); }
            else { hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            ConversationOrigin(view, original).IsFocused.Should().BeTrue();
            view.DetailsVisible.Should().BeFalse();
            reader.FindControl<TextBox>("ContentReader")!.Text.Should().BeEmpty();

            await f.Model.OpenConversationDetailAsync(original);
            var next = f.Model.Sessions.First(row => row.Authority != f.Conversation.Authority);
            await f.Model.SelectAsync(next);
            f.Model.ComposerBody = "other conversation input";
            f.Window.UpdateLayout();
            var composer = view.FindControl<TextBox>("SessionComposer")!;
            composer.Focus().Should().BeTrue();
            hide.IsEffectivelyVisible.Should().BeFalse();
            hide.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            composer.IsFocused.Should().BeTrue("a delayed old return cannot choose a replacement origin");
            f.Model.SelectedSessionRecord.Should().Be(next);
            f.Model.ComposerBody.Should().Be("other conversation input");
            view.DetailsVisible.Should().BeFalse();
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Fact]
    public async Task ChooserHasNoReturnActionAndHidingAnExactItemRestoresItsOrigin()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.SelectConversation();
            f.Admission.AllowUnavailable = true;
            f.Model.ComposerBody = "explicit choice required";
            await f.Model.SubmitConversationAsync();
            await f.Model.ReadConversationAsync();
            Dispatcher.UIThread.RunJobs();
            var view = f.Window!.SessionView;
            await view.ShowAvailableDetailsAsync(f.Model);
            view.FindControl<Button>("BackToConversation")!.IsEffectivelyVisible.Should().BeFalse();
            view.GetVisualDescendants().OfType<DetailContentView>().Should().BeEmpty();
            var original = f.Model.ConversationMessages.Single();
            await f.Model.OpenConversationDetailAsync(original);
            f.Window.FindControl<Button>("HideSessionDetails")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ConversationOrigin(view, original).IsFocused.Should().BeTrue();
            f.Admission.Calls.Should().Be(1);
        });
    }

    [Fact]
    public async Task EvidenceNeverInventsAConversationOrigin()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new Fixture();
            await f.Initialize();
            await f.Run("show sessions");
            await f.Run("select the first session");
            (await f.Model.ReadEvidenceDetailsAsync(Kora.Core.Diagnostics.EvidenceSource.Log)).Should().BeTrue(f.Model.Status);
            var view = f.Window!.SessionView;
            view.FindControl<Button>("BackToConversation")!.IsEffectivelyVisible.Should().BeFalse();
            view.FindControl<TextBlock>("DetailNavigationStatus")!.IsEffectivelyVisible.Should().BeFalse();
            view.DetailsVisible.Should().BeTrue();
            f.Window.FindControl<Button>("HideSessionDetails")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.FindControl<TextBox>("SessionComposer")!.IsFocused.Should().BeTrue(
                "without an originating message, hiding Details returns keyboard focus to the message box");
            f.Admission.Calls.Should().Be(0);
            f.Model.ConversationMessages.Should().BeEmpty();
        });
    }

    private static Button ConversationOrigin(SessionInteractionView view, ConversationMessage original) =>
        view.FindControl<TabControl>("ConversationTabs")!.GetVisualDescendants().OfType<Button>()
            .Single(button => string.Equals(button.Name, "OpenConversationDetail", StringComparison.Ordinal)
                && Equals(button.DataContext, original));
}
