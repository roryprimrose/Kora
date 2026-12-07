using System.Diagnostics;

using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Auditing;
using Kora.Core.Configuration;
using Kora.Core.Configuration.RegisteredSettings;
using Kora.Core.Conversation;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Configuration;

public sealed partial class AppearanceConfigurationServiceTests
{
    [Fact]
    public async Task EveryRegisteredAppearanceResetMatchesAuthoritativeResetIncludingSavedDefaultProvenance()
    {
        using var listener = ListenToSuggestions();
        foreach (var descriptor in RegisteredSettingRegistry.Settings.Where(item => item.Setting != RegisteredSetting.ResponseTimeout
            && AppearanceOptionRegistry.Options.Any(option => string.Equals(option.Id, item.Id, StringComparison.Ordinal))))
        {
            var f = new Fixture();
            var native = new Fixture();
            f.Store.Text["appearance-theme.txt"] = "Light";
            native.Store.Text["appearance-theme.txt"] = "Light";
            var option = AppearanceOptionRegistry.Options.Single(item => string.Equals(item.Id, descriptor.Id, StringComparison.Ordinal)).Option;
            var before = f.Service.Get(option);
            var message = Suggestion($"reset {descriptor.Id}");
            AppearanceSuggestionReview review;
            using (BeginSuggestionInput(SuggestionInput(message.Request)))
            {
                review = await AppearanceSuggestionReview.ReviewAsync(f.Service, message, () => true,
                    _ => Task.CompletedTask, TestContext.Current.CancellationToken);
                review.Description.Should().Contain(before.Value == before.Descriptor.Default ? "Reset is unchanged" : "Reset saves")
                    .And.Contain("authoritative default").And.Contain("options are unchanged");
                f.Store.Writes.Should().Be(0);
                f.Audit.Events.Should().BeEmpty();
                await review.Invoking(item => item.ConfirmAsync(TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
            }
            using (review)
            using (BeginSuggestionInput(SuggestionInput(message.Request)))
            {
                (await review.ConfirmAsync(TestContext.Current.CancellationToken)).Succeeded.Should().BeTrue();
                await review.Invoking(item => item.ConfirmAsync(TestContext.Current.CancellationToken)).Should().ThrowAsync<InvalidOperationException>();
            }
            var reset = native.Service.ProposeReset(option, native.Service.Get(option).Revision,
                SecurityAuditInitiator.LocalUser, RequestOrigin.LocalUi, () => true);
            (await native.Service.ApplyAsync(reset, TestContext.Current.CancellationToken)).Succeeded.Should().BeTrue();
            f.Service.Get(option).Should().Be(native.Service.Get(option));
            f.Service.Get(option).IsSaved.Should().Be(before.Value == before.Descriptor.Default ? before.IsSaved : true);
            f.Store.Text.Should().BeEquivalentTo(native.Store.Text);
            f.Audit.Events.Select(item => (item.ActionId, item.Outcome, item.Initiator)).Should()
                .Equal(native.Audit.Events.Select(item => (item.ActionId, item.Outcome, item.Initiator)));
        }
    }

    [Theory]
    [InlineData("reset settings.speech-audio.input.command-start-wait")]
    [InlineData("reset settings.speech-audio.input.reply-start-wait")]
    [InlineData("reset settings.speech-audio.input.trailing-silence")]
    public async Task AppearanceResetRejectsCaptureTimingWithoutSourceReadsOrEffects(string text)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion(text);
        var sourceReads = 0;
        using var input = BeginSuggestionInput(SuggestionInput(message.Request));
        await FluentActions.Awaiting(() => AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
            () => true, _ => { sourceReads++; return Task.CompletedTask; }, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidDataException>();
        sourceReads.Should().Be(0);
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task RegisteredAppearanceSuggestionCannotRelabelAnOriginalSystemSource()
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion(origin: RequestOrigin.HostSystem);
        using var input = BeginSuggestionInput(SuggestionInput(message.Request));
        await FluentActions.Awaiting(() => AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
            () => true, _ => Task.CompletedTask, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Fact]
    public async Task RegisteredAppearanceSuggestionCannotReuseOriginalModelRequestAsConfirmation()
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion();
        AppearanceSuggestionReview review;
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => true,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        using (review)
        using (BeginSuggestionInput(message.Request))
        {
            await FluentActions.Awaiting(() => review.ConfirmAsync(TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>();
            review.Available.Should().BeTrue("a rejected input is not a confirmation");
        }
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    private static ActivityListener ListenToSuggestions()
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static HostRequest SuggestionInput(HostRequest original, RequestOrigin origin = RequestOrigin.LocalUi) =>
        new(new(Guid.NewGuid()), original.SessionId, new(Guid.NewGuid()), origin);

    private static ConversationMessage Suggestion(string text = "set settings.appearance.theme-and-reading.theme to dark",
        RequestOrigin origin = RequestOrigin.LocalUi)
    {
        var request = HostRequest.Create(origin);
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), request, ModelProviderSelection.OllamaCandidate);
        return new(request, new(1), 1, 3, DateTimeOffset.UtcNow, "Suggest a more readable appearance.",
            ModelTurnOutcome.Succeeded, ModelTurnReason.None)
        {
            Version = 2, Execution = provenance, ExecutionMetadataRevision = 0,
            AssistantResponse = new(provenance, text),
        };
    }

    private static HostActivity BeginSuggestionInput(HostRequest request) =>
        HostActivity.BeginRoot(request, HostActivityLayer.Desktop, HostOperation.Request);

    [Fact]
    public async Task SuggestionReviewShowsSavedCurrentValueWithoutWriting()
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        fixture.Store.Text["appearance-theme.txt"] = "Light";
        var message = Suggestion();
        using var input = BeginSuggestionInput(SuggestionInput(message.Request));
        using var review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
            () => true, _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        review.Description.Should().Contain("current light (saved); proposed dark mode");
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuggestionReviewRechecksEligibilityAndExactIssuingRequestAfterSourceRead(bool replaceRequest)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion();
        var read = false;
        HostActivity? replacement = null;
        ExecutionContext? replacementContext = null;
        bool Eligible()
        {
            if (!read) { return true; }
            if (!replaceRequest) { return false; }
            replacement = BeginSuggestionInput(SuggestionInput(message.Request));
            replacementContext = ExecutionContext.Capture();
            return true;
        }
        using var input = BeginSuggestionInput(SuggestionInput(message.Request));
        try
        {
            await FluentActions.Awaiting(() => AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
                Eligible, _ => { read = true; return Task.CompletedTask; }, TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("The original appearance review input changed.");
            fixture.Store.Writes.Should().Be(0);
            fixture.Audit.Events.Should().BeEmpty();
        }
        finally
        {
            // Retire the hostile callback's scope in the exact execution context that created it.
            if (replacementContext is not null)
            {
                ExecutionContext.Run(replacementContext, _ => replacement!.Dispose(), null);
            }
        }
    }

    [Fact]
    public async Task SuggestionReviewRejectsInvocationScopedInputEvenInOriginalSession()
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion();
        using var input = BeginSuggestionInput(new(new(Guid.NewGuid()), message.Request.SessionId,
            new(Guid.NewGuid()), RequestOrigin.LocalUi, new(Guid.NewGuid())));
        await FluentActions.Awaiting(() => AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
            () => true, _ => Task.CompletedTask, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidOperationException>();
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("set settings.appearance.theme-and-reading.theme to dark", "current system (default); proposed dark mode", "appearance-theme.txt", "Dark")]
    [InlineData("set settings.appearance.theme-and-reading.reduced-motion to true", "current false (default); proposed true boolean", "appearance-reduced-motion-enabled.txt", "True")]
    [InlineData("set settings.appearance.theme-and-reading.reader-text-scale to 125", "current 100 (default); proposed 125 percent", "reader-text-scale-percent.txt", "125")]
    [InlineData("set settings.appearance.response-window.response-timeout to 15", "current 5 (default); proposed 15 seconds", "response-timeout-seconds.txt", "15")]
    public async Task SuggestionReviewIsInertUntilSeparateOriginalUserConfirmation(string text, string description,
        string file, string saved)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion(text);
        var reads = 0;
        Task Validate(CancellationToken _) { reads++; return Task.CompletedTask; }
        AppearanceSuggestionReview review;
        using (var input = BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => true, Validate,
                TestContext.Current.CancellationToken);
            review.Description.Should().Contain(description).And.Contain("shared device-local");
            fixture.Store.Writes.Should().Be(0);
            fixture.Audit.Events.Should().BeEmpty();
            await review.Invoking(value => value.ConfirmAsync(TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>();
            review.Available.Should().BeTrue();
            input.Complete(HostOperationOutcome.Completed);
        }
        using (var input = BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            var result = await review.ConfirmAsync(TestContext.Current.CancellationToken);
            result.Outcome.Should().Be(AppearanceApplyOutcome.Applied);
            fixture.Store.Text.Should().ContainKey(file).WhoseValue.Should().Be(saved);
            fixture.Audit.Events.Should().OnlyContain(item => item.Initiator == SecurityAuditInitiator.LocalUser);
            fixture.Audit.Events.Select(item => item.Outcome).Should()
                .Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Succeeded);
            review.Description.Should().BeEmpty();
            review.Available.Should().BeFalse();
            await review.Invoking(value => value.ConfirmAsync(TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>();
            input.Complete(HostOperationOutcome.Completed);
        }
        reads.Should().Be(2);
    }

    [Theory]
    [InlineData("set settings.appearance.theme-and-reading.theme to ultraviolet")]
    [InlineData("set settings.appearance.theme-and-reading.reader-text-scale to 999")]
    [InlineData("set settings.appearance.theme-and-reading.reader-text-scale to 1.25")]
    [InlineData("set settings.appearance.response-window.response-timeout to 0")]
    [InlineData("set settings.speech-audio.output.summary-words to 40")]
    [InlineData("reset settings.appearance.theme-and-reading.theme to system")]
    [InlineData("set settings.appearance.theme-and-reading.theme to dark\nand do something else")]
    [InlineData("I changed your theme to dark.")]
    public async Task SuggestionReviewRejectsInvalidOrOutOfScopeAnswerWithoutAnyWrite(string text)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion(text);
        using var input = BeginSuggestionInput(SuggestionInput(message.Request));
        await FluentActions.Awaiting(() => AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
            () => true, _ => Task.CompletedTask, TestContext.Current.CancellationToken))
            .Should().ThrowAsync<InvalidDataException>();
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("voice")]
    [InlineData("missing")]
    [InlineData("closed")]
    [InlineData("stopped-current")]
    [InlineData("cancelled")]
    [InlineData("unavailable")]
    [InlineData("source")]
    [InlineData("original-request")]
    [InlineData("reset-voice")]
    [InlineData("reset-original-request")]
    [InlineData("reset-source")]
    public async Task SuggestionReviewFailsClosedWithoutExactAdmittedOriginalSource(string fault)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var reset = fault.StartsWith("reset-", StringComparison.Ordinal);
        if (reset) { fault = fault[6..]; }
        var message = Suggestion(reset ? "reset settings.appearance.theme-and-reading.theme" : "set settings.appearance.theme-and-reading.theme to dark",
            origin: fault is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
        if (fault is "unavailable")
        {
            message = message with { Outcome = ModelTurnOutcome.Unavailable, AssistantResponse = null };
        }
        using var input = fault is "missing" ? null : BeginSuggestionInput(fault switch
        {
            "foreign" => HostRequest.Create(RequestOrigin.LocalUi),
            "original-request" => message.Request,
            _ => SuggestionInput(message.Request),
        });
        if (fault is "closed") { input!.Complete(HostOperationOutcome.Completed); }
        if (fault is "stopped-current")
        {
            await Task.Run(() => input!.Activity!.Stop(), TestContext.Current.CancellationToken);
        }
        var token = fault is "cancelled" ? new CancellationToken(true) : TestContext.Current.CancellationToken;
        await FluentActions.Awaiting(() => AppearanceSuggestionReview.ReviewAsync(fixture.Service, message,
            () => fault is not "source", _ => Task.CompletedTask, token)).Should().ThrowAsync<Exception>();
        fixture.Store.Writes.Should().Be(0);
        fixture.Audit.Events.Should().BeEmpty();
    }

    [Theory]
    [InlineData("cancel", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("privacy", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("foreign", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("voice", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("source", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("cancelled", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("during-validation", "set settings.appearance.theme-and-reading.theme to dark")]
    [InlineData("cancel", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("privacy", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("foreign", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("voice", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("source", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("cancelled", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("during-validation", "set settings.appearance.theme-and-reading.reduced-motion to true")]
    [InlineData("cancel", "reset settings.appearance.theme-and-reading.theme")]
    [InlineData("privacy", "reset settings.appearance.theme-and-reading.theme")]
    [InlineData("foreign", "reset settings.appearance.theme-and-reading.theme")]
    [InlineData("voice", "reset settings.appearance.theme-and-reading.theme")]
    [InlineData("source", "reset settings.appearance.theme-and-reading.theme")]
    [InlineData("cancelled", "reset settings.appearance.theme-and-reading.theme")]
    [InlineData("during-validation", "reset settings.appearance.theme-and-reading.theme")]
    public async Task SuggestionConfirmationRevokesOnLifecycleOrAdmissionChange(string fault, string text)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion(text);
        var eligible = true;
        var failRead = false;
        AppearanceSuggestionReview? review = null;
        Task Validate(CancellationToken _)
        {
            if (failRead)
            {
                if (fault is "during-validation") { review!.Dispose(); }
                else { throw new InvalidOperationException("Exact source changed."); }
            }
            return Task.CompletedTask;
        }
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => eligible,
                Validate, TestContext.Current.CancellationToken);
        }
        using (review)
        {
            if (fault is "cancel") { review.Dispose(); }
            if (fault is "privacy") { eligible = false; }
            failRead = fault is "source" or "during-validation";
            using var input = BeginSuggestionInput(fault is "foreign" ? HostRequest.Create(RequestOrigin.LocalUi)
                : SuggestionInput(message.Request, fault is "voice" ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi));
            var token = fault is "cancelled" ? new CancellationToken(true) : TestContext.Current.CancellationToken;
            await review.Invoking(value => value.ConfirmAsync(token)).Should().ThrowAsync<Exception>();
            fixture.Store.Writes.Should().Be(0);
            fixture.Audit.Events.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task SuggestionConfirmationKeepsReviewedRevisionAndDoesNotOverwriteNewerSettings()
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion();
        AppearanceSuggestionReview review;
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => true,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        fixture.Store.Text["appearance-theme.txt"] = "Light";
        fixture.Service.Reload();
        review.Available.Should().BeFalse("the exact reviewed revision is no longer current");
        using (review)
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            var result = await review.ConfirmAsync(TestContext.Current.CancellationToken);
            result.Outcome.Should().Be(AppearanceApplyOutcome.Stale);
            fixture.Store.Text["appearance-theme.txt"].Should().Be("Light");
            fixture.Store.Writes.Should().Be(0);
            review.Description.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuggestionConfirmationDoesNotClaimSuccessOnPersistenceOrAuditFailure(bool audit)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion();
        AppearanceSuggestionReview review;
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => true,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        if (audit) { fixture.Audit.BeforeRequested = () => throw new IOException("Audit unavailable."); }
        else { fixture.Store.Failure = new IOException("Write unavailable."); }
        using (review)
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            if (audit)
            {
                await review.Invoking(value => value.ConfirmAsync(TestContext.Current.CancellationToken))
                    .Should().ThrowAsync<IOException>();
            }
            else
            {
                (await review.ConfirmAsync(TestContext.Current.CancellationToken)).Outcome.Should().Be(AppearanceApplyOutcome.Failed);
            }
            fixture.Store.Writes.Should().Be(0);
            review.Available.Should().BeFalse();
            fixture.Audit.Events.Should().NotContain(item => item.Outcome == SecurityAuditOutcome.Succeeded);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SuggestionConfirmationSurfacesTerminalAuditFailureWithoutFabricatingRollback(bool reader)
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion(reader ? "set settings.appearance.theme-and-reading.reader-text-scale to 125" : "set settings.appearance.theme-and-reading.theme to dark");
        AppearanceSuggestionReview review;
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => true,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        fixture.Audit.BeforeSuccess = () => throw new IOException("Terminal audit unavailable.");
        using (review)
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            await review.Invoking(value => value.ConfirmAsync(TestContext.Current.CancellationToken))
                .Should().ThrowAsync<IOException>();
            fixture.Store.Text.Should().ContainKey(reader ? "reader-text-scale-percent.txt" : "appearance-theme.txt");
            review.Available.Should().BeFalse();
            review.Description.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task SuggestionConfirmationPreservesFreshHostTraceAndRechecksAfterRequestedAudit()
    {
        using var listener = ListenToSuggestions();
        var fixture = new Fixture();
        var message = Suggestion();
        var eligible = true;
        AppearanceSuggestionReview review;
        using (BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            review = await AppearanceSuggestionReview.ReviewAsync(fixture.Service, message, () => eligible,
                _ => Task.CompletedTask, TestContext.Current.CancellationToken);
        }
        Activity? policy = null;
        Activity? storage = null;
        fixture.Audit.BeforeRequested = () =>
        {
            storage = Activity.Current;
            eligible = false;
        };
        using (review)
        using (var input = BeginSuggestionInput(SuggestionInput(message.Request)))
        {
            using var captured = new ActivityListener
            {
                ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
                ActivityStopped = activity =>
                {
                    if (activity.ParentSpanId == input.Activity!.SpanId) { policy = activity; }
                },
            };
            ActivitySource.AddActivityListener(captured);
            await review.Invoking(value => value.ConfirmAsync(TestContext.Current.CancellationToken))
                .Should().ThrowAsync<InvalidOperationException>();
            policy.Should().NotBeNull();
            storage.Should().NotBeNull();
            policy!.TraceId.Should().Be(input.Activity!.TraceId);
            storage!.TraceId.Should().Be(input.Activity.TraceId);
            storage.ParentSpanId.Should().Be(policy.SpanId);
            policy.Status.Should().Be(ActivityStatusCode.Error);
            storage.Status.Should().Be(ActivityStatusCode.Error);
            storage.TagObjects.Should().NotContain(tag => Equals(tag.Value, message.Body)
                || Equals(tag.Value, message.AssistantResponse!.Body));
            fixture.Store.Writes.Should().Be(0);
            fixture.Audit.Events.Select(item => item.Outcome).Should()
                .Equal(SecurityAuditOutcome.Requested, SecurityAuditOutcome.Denied);
        }
    }
}
