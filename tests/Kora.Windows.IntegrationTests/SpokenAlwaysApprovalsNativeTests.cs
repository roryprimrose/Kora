using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Application.Presentation;
using Kora.Core.Authorization;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests;

[Collection(nameof(HeadlessUiTestGroup))]
public sealed class SpokenAlwaysApprovalsNativeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeCallsCardReviewsAndConfirmsOrCancelsOnlyTheSeparateAlwaysPreference(bool cancel)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            SettingsWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SettingsWindow>((value, _) => window = value);
            controller.Navigate(SettingsSection.Calls, static () => true);
            var settings = window ?? throw new InvalidOperationException("Native Settings did not open.");
            try
            {
                SetReviewVisibility(false);
                settings.GetVisualDescendants().OfType<TextBlock>()
                    .Where(block => block.IsEffectivelyVisible && block.Text != null
                        && block.Text.StartsWith("Automatic call detection", StringComparison.Ordinal))
                    .Should().ContainSingle()
                    .Which.Text.Should().Be("Automatic call detection isn't available in this app instance.");
                settings.GetVisualDescendants().OfType<TextBlock>()
                    .Should().Contain(block => block.IsEffectivelyVisible
                        && block.Text == "Manual call controls are unavailable. Call protections remain active.");

                void SetReviewVisibility(bool pending)
                {
                    Dispatcher.UIThread.RunJobs();
                    settings.UpdateLayout();
                    settings.FindControl<Button>("ReviewSpokenAlwaysApprovals")!.IsEffectivelyVisible.Should().Be(!pending);
                    settings.FindControl<Button>("ConfirmSpokenAlwaysApprovals")!.IsEffectivelyVisible.Should().Be(pending);
                    settings.FindControl<Button>("CancelSpokenAlwaysApprovals")!.IsEffectivelyVisible.Should().Be(pending);
                }

                async Task Click(string name)
                {
                    settings.UpdateLayout();
                    var button = settings.FindControl<Button>(name)!;
                    button.IsEffectivelyVisible.Should().BeTrue();
                    button.IsEffectivelyEnabled.Should().BeTrue();
                    await ((AsyncCommand)button.Command!).ExecuteAsync();
                }
                await Click("ReviewSpokenAlwaysApprovals");
                SetReviewVisibility(true);
                f.Main.SpokenAlwaysApprovalsStatus.Should().Contain("without asking again");
                await Click(cancel ? "CancelSpokenAlwaysApprovals" : "ConfirmSpokenAlwaysApprovals");
                SetReviewVisibility(false);
                new LocalCallAwarePreferences(f, NullLogger<LocalCallAwarePreferences>.Instance).Load()
                    .Should().Be(new CallAwareSettings(true, false, false, !cancel));
                f.Main.IsVoiceEnabled.Should().BeFalse();
                f.Main.HasVoiceConsent.Should().BeFalse();
            }
            finally { settings.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClosingOrHidingSettingsCannotReviveAnAlwaysReviewAfterReopening(bool hide)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new NativeUxFixtureSession(Path.GetTempPath());
            await f.InitializeAsync();
            await f.Main.SetAllowVoiceActivationDuringCallsAsync(false);
            using var controller = new SettingsWindowController(f.Main, NullLogger<SettingsWindowController>.Instance);
            SettingsWindow? window = null;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<SettingsWindow>((value, _) => window = value);
            controller.Navigate(SettingsSection.Calls, static () => true);
            await f.Main.ReviewSpokenAlwaysApprovalsCommand.ExecuteAsync();
            if (hide) { window!.Hide(); }
            else { window!.Close(); }
            controller.Navigate(SettingsSection.Calls, static () => true);
            Dispatcher.UIThread.RunJobs();
            try
            {
                await FluentActions.Awaiting(() => f.Main.ConfirmSpokenAlwaysApprovalsCommand.ExecuteAsync())
                    .Should().ThrowAsync<InvalidOperationException>();
                new LocalCallAwarePreferences(f, NullLogger<LocalCallAwarePreferences>.Instance).Load()
                    !.AllowSpokenAlwaysApprovalsDuringCalls.Should().BeFalse();
            }
            finally { window!.Close(); }
        });
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task ProtectedCallAlwaysRequiresBothSettingsAndPersistsTheActualVoiceChannel(
        bool spokenApprovals, bool spokenAlways)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            f.Policy = f.Policy with { IsProtectedCall = true, AllowSpokenApprovalsDuringCalls = spokenApprovals,
                AllowSpokenAlwaysApprovalsDuringCalls = spokenAlways };
            await f.PublishAsync();
            var question = await f.PresentAsync();
            var model = new NativeQuestionViewModel(question, f.Questions, f.Authorization,
                new(f.Store, f.Time), static () => true, f.Time, NullLogger<NativeQuestionViewModel>.Instance);
            var window = new QuestionWindow(model, new(NullLogger<NativeDetailRenderer>.Instance));
            try
            {
                await HeadlessSession.ShowActivatedAsync(window);
                var target = model.CaptureSpokenToolApproval(static () => true)!;
                var result = await target.AnswerAsync(new(SpokenApprovalReply.Operation.Always),
                    RequestOrigin.ActivatedVoice, static () => true);
                if (!spokenApprovals || !spokenAlways)
                {
                    result.Outcome.Should().Be(HostInteractionOutcome.Denied);
                    model.Completion.IsCompleted.Should().BeFalse();
                    f.Count("perpetual_grants").Should().Be(0);
                    window.FindControl<Button>("ReviewQuestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await ((QuestionView)window.Content!).InteractionOperation;
                    Dispatcher.UIThread.RunJobs();
                    model.Edit(new(["perpetual"]));
                    model.CanSubmit.Should().BeTrue(model.Status);
                    await model.SubmitAsync();
                    var approved = await model.Completion;
                    approved.Outcome.Should().Be(HostInteractionOutcome.Approved, approved.Reason);
                    approved.Question!.AnswerChannel.Should().Be(RequestOrigin.LocalUi);
                    approved.Grant!.Scope.Should().Be(OperationGrantScope.Perpetual);
                    return;
                }
                result.Outcome.Should().Be(HostInteractionOutcome.Approved);
                f.Count("scoped_grants").Should().Be(0);
                f.Count("perpetual_grants").Should().Be(1);
                f.Reopen();
                await f.Store.InitializeAsync(f.Token);
                var grant = (await f.Store.ReadGrantsAsync(f.Token)).Should().ContainSingle().Subject;
                grant.Scope.Should().Be(OperationGrantScope.Perpetual);
                grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
                using var connection = f.OpenRaw();
                using var read = connection.CreateCommand();
                read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                using var envelope = JsonDocument.Parse((string)read.ExecuteScalar()!);
                envelope.RootElement.GetProperty("ApprovalAnswerChannel").GetInt32()
                    .Should().Be((int)RequestOrigin.ActivatedVoice);
                envelope.RootElement.GetProperty("ApprovalId").GetProperty("Value").GetGuid()
                    .Should().Be(grant.Id.Value);
            }
            finally
            {
                window.Close();
                await model.OperationQuiescence;
            }
        });
    }
}
