using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.Scripts;
using Kora.Application.Skills;
using Kora.Core.Authorization;
using Kora.Core.Communication;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Definitions.Skills;
using Kora.Windows.IntegrationTests.Audio;
using Kora.Windows.IntegrationTests.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class PermissionDocumentTests
{
    [WindowsFact]
    public async Task Exact_skill_link_tracks_availability_without_removing_or_selecting_the_permission()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var package = EmbeddedSkillCatalogue.Load().Packages.First();
            var binding = BundledActionBinding.Create(EmbeddedFixedActionCatalogue.Resolve(package), new string('a', 64), new string('b', 64));
            f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), binding, f.Proposal.Effect, f.Proposal.ExpiresAt);
            await f.PublishAsync();
            var grant = await f.GrantAsync("perpetual");
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, managementView: true);
            var preferences = new ArtifactUsePreferences(f.Paths);
            var source = new CustomizationSource(package.Manifest.Id, CustomizationKind.Skill,
                CustomizationScope.BuiltIn, package.Manifest.Name, "bundled", "instructions.md");
            PermissionComponent.Link.From(source with { Scope = CustomizationScope.User }).Should().BeNull();
            var window = new Window { Width = 850, Height = 800 };
            using var view = new ExactGrantsView(window, static () => true, model)
            {
                ComponentLink = PermissionComponent.Link.From(source),
                UsePreferences = preferences,
            };
            window.Content = view;
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                await view.RouteOperation;
                window.UpdateLayout();
                var status = view.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("permission-route"));
                status.Text.Should().Be("Selected skill");
                preferences.SetDisabled(source.Id, true);
                Dispatcher.UIThread.RunJobs();
                await view.RouteOperation;
                status.Text.Should().Contain("Skill off in Components");
                model.SelectedPermission.Should().BeNull();
                model.PermissionRows.Should().ContainSingle().Which.CanReviewRemoval.Should().BeTrue();
                (await f.Store.InspectExactGrantAsync(grant.Id, f.Token))!.Grant.Should().Be(grant);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saved_script_is_local_read_only_and_reopened_by_exact_reference_without_changing_selection(bool inChat)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            await WindowsSqliteConversationTests.FinishInitial(f);
            var conversation = InteractionStorageFixture.OriginalUserRequest(f.Request.SessionId);
            using (var root = HostActivity.BeginRoot(conversation, HostActivityLayer.Application, HostOperation.Request))
            {
                await f.Store.RetainConversationMessageAsync(conversation, new(1), 1, "Show a message.", static () => true, f.Token);
                await f.Store.BeginConversationExecutionAsync(conversation,
                    new(new(Guid.NewGuid()), conversation, ModelProviderSelection.OllamaCandidate), 1, static () => true, f.Token);
                root.Complete(HostOperationOutcome.Completed);
            }
            var invocation = new HostRequest(conversation.RequestId, conversation.SessionId, conversation.TaskId,
                conversation.Origin, new(Guid.NewGuid()));
            const string text = "  Write-Output 'private'\r\n# second line\r\n";
            var identity = ScriptIdentity.ForModelText("Claude", text, "Show two lines", "model-a");
            var review = ScriptPermissionReview.ForScript(invocation, identity, new(identity.Name, text, TimeSpan.FromMinutes(1)),
                new([], []));
            using var native = new NativeQuestionHost(f.Store, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            native.BindGate(static () => true);
            native.BindAdmissionRevision(static () => 1);
            native.BindPrivateRevision(static () => 1);
            native.BindCallObservation(static () => new(1, CallState.Clear, false, CallAwareSettings.Default));
            using (var presenting = HostActivity.BeginRoot(invocation, HostActivityLayer.Desktop, HostOperation.Presentation))
            {
                var presentation = await native.RequestScriptPermissionAsync(review, new(1), static () => true, async question =>
                {
                    var prompt = new QuestionWindow(question, new NativeDetailRenderer(NullLogger<NativeDetailRenderer>.Instance));
                    try
                    {
                        prompt.Show();
                        await question.ReviewAsync();
                        question.Edit(new([inChat ? "session" : "perpetual"]));
                        question.CanSubmit.Should().BeTrue("the current review must be displayed before approval");
                        await question.SubmitAsync();
                        question.Completion.IsCompleted.Should().BeTrue();
                    }
                    finally { prompt.Close(); }
                }, f.Token);
                presentation.Decision.Outcome.Should().Be(HostInteractionOutcome.Approved);
                presentation.Decision.Grant!.UseCount.Should().Be(0);
                presenting.Complete(HostOperationOutcome.Completed);
            }
            f.Count("saved_scripts").Should().Be(1);
            WindowsSqliteConversationTests.AuditText(f).Should().NotContain("Write-Output");
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            var access = new WindowsSqliteSessionWorkspaceTests.Access();
            using var model = new ExactGrantsViewModel(f.Store, control, access, () => true,
                NullLogger<ExactGrantsViewModel>.Instance, managementView: true, managementSession: inChat ? conversation.SessionId : null);
            var window = new ExactGrantsWindow(model) { Width = 1200 };
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                model.PermissionSearch = "two lines";
                var row = model.PermissionRows.Single();
                window.UpdateLayout();
                var list = window.GetVisualDescendants().OfType<ListBox>()
                    .Single(item => item.DataContext is PermissionTypeChoice { Label: "Scripts" });
                list.SelectedItem = row;
                window.UpdateLayout();
                var audit = f.Count("security_audit_events");
                var view = window.View;
                var presentations = 0;
                var retired = false;
                if (inChat)
                {
                    view.PresentConversationDocument = (target, path, title) =>
                    {
                        target.Should().BeSameAs(row);
                        path.Should().BeNull();
                        title.Should().Contain("model-a");
                        presentations++;
                        return true;
                    };
                    view.ClearConversationDocuments = () => retired = true;
                }
                var open = list.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, "View script"));
                open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.DocumentOperation;
                window.UpdateLayout();
                var body = window.FindControl<ContentControl>("DocumentBody")!;
                var tabs = window.FindControl<WrapPanel>("SourceTabs")!;
                var source = body.Content.Should().BeOfType<ReadOnlySourceView>().Which;
                await source.Code.Pending;
                window.FindControl<TextBlock>("DocumentHeading")!.Text.Should().Contain("model-a").And.Contain("Show two lines");
                source.Code.Status.Should().Contain("PowerShell");
                source.Code.SelectionReader!.Text.Should().Be(text);
                source.Code.SelectionReader.IsReadOnly.Should().BeTrue();
                source.GetVisualDescendants().OfType<TextBox>().Single(input =>
                    AutomationProperties.GetName(input) is "Find in source").Text = "private";
                source.FindNext();
                source.Code.SelectionReader.SelectedText.Should().Be("private");
                var transfer = new RoutedEventArgs(TextBox.CopyingToClipboardEvent);
                source.Code.SelectionReader.RaiseEvent(transfer);
                transfer.Handled.Should().BeTrue();
                if (inChat)
                {
                    view.ShowConversationInventory();
                    body.Content.Should().BeNull();
                    retired.Should().BeFalse();
                }
                await view.OpenDocumentAsync(row);
                tabs.Children.Should().HaveCount(inChat ? 0 : 1);
                presentations.Should().Be(inChat ? 2 : 0);
                source.Code.SelectionReader.Text.Should().BeEmpty();
                list.SelectedItem.Should().BeSameAs(row);
                model.PermissionSearch.Should().Be("two lines");
                f.Count("security_audit_events").Should().Be(audit);
                var second = (ReadOnlySourceView)body.Content!;
                access.ControlRevision++;
                model.SynchronizeAuthority();
                retired.Should().Be(inChat);
                body.Content.Should().BeNull();
                tabs.Children.Should().BeEmpty();
                second.Code.SelectionReader!.Text.Should().BeEmpty();
                await model.RefreshAsync(f.Token);
                row = model.PermissionRows.Single();
                f.Mutate("DELETE FROM saved_scripts;");
                await view.OpenDocumentAsync(row);
                body.Content.Should().BeOfType<TextBlock>();
                window.FindControl<TextBlock>("DocumentHeading")!.Text.Should().Contain("isn't available");
                model.SelectedPermission = row;
                await model.ReviewRowRemovalAsync(row, f.Token);
                model.CanRevoke.Should().BeTrue();
                await model.CancelRemovalCommand.ExecuteAsync();
                model.CanRevoke.Should().BeFalse();
                f.Count("security_audit_events").Should().Be(audit);
            }
            finally { window.Close(); }
        });
    }

    [WindowsFact]
    public async Task Skill_files_open_in_separate_tabs_and_back_preserves_the_list()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            var package = EmbeddedSkillCatalogue.Load().Packages.First();
            var binding = BundledActionBinding.Create(EmbeddedFixedActionCatalogue.Resolve(package), new string('a', 64), new string('b', 64));
            f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1), binding, f.Proposal.Effect, f.Proposal.ExpiresAt);
            await f.PublishAsync();
            await f.GrantAsync("perpetual");
            await using var control = new ExactGrantControlAdmission(f.Store, f.Store, new(f.Tasks), f.Authorization);
            using var model = new ExactGrantsViewModel(f.Store, control, new WindowsSqliteSessionWorkspaceTests.Access(),
                () => true, NullLogger<ExactGrantsViewModel>.Instance, managementView: true);
            var window = new ExactGrantsWindow(model);
            window.Show();
            try
            {
                await model.RefreshAsync(f.Token);
                var row = model.PermissionRows.Single();
                model.SelectedPermission = row;
                await window.View.OpenDocumentAsync(row);
                var viewport = window.FindControl<ScrollViewer>("PermissionViewport")!;
                viewport.IsVisible.Should().BeFalse();
                var tree = window.FindControl<TreeView>("SourceTree")!;
                tree.SelectedItem.Should().NotBeNull();
                await window.View.OpenDocumentAsync(row, package.Manifest.EntryPoint.Replace('\\', '/'));
                window.UpdateLayout();
                var tabs = window.FindControl<WrapPanel>("SourceTabs")!;
                tabs.Children.Should().HaveCount(2);
                var close = tabs.GetVisualDescendants().OfType<Button>().Last(button => Equals(button.Content, "×"));
                close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.View.DocumentOperation;
                tabs.Children.Should().ContainSingle();
                window.FindControl<Button>("BackToPermissions")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                viewport.IsVisible.Should().BeTrue();
                model.SelectedPermission.Should().BeSameAs(row);
                window.FindControl<ContentControl>("DocumentBody")!.Content.Should().BeNull();
                await model.RefreshAsync(f.Token);
                tabs.Children.Should().BeEmpty();
            }
            finally { window.Close(); }
        });
    }
}
