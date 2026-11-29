using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Windows.IntegrationTests.Dependencies;
using Kora.Windows.IntegrationTests.Storage;

namespace Kora.Windows.IntegrationTests;

public sealed partial class HostedClaudeSessionRequestTests
{
    [Theory]
    [InlineData(RequestOrigin.LocalUi, false)]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    public async Task OrdinaryHostedSubmitCompletesOneQuestionObservationAndFinalWithExactHistoryAndPhysicalBudget(
        RequestOrigin channel, bool observationFirst)
    {
        using var f = new InteractionStorageFixture();
        f.Time.UseFrozenTimers = true;
        await f.InitializeAsync(); await WindowsSqliteConversationTests.FinishInitial(f);
        await using var c = new Composition(f); await c.InitializeAsync();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var earlier = await c.Conversation.SubmitAsync(target, "earlier whole hosted question", () => true, f.Token);
        earlier.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var earlierPosts = c.Http.Requests.Count(item => item.Method is "POST");
        var earlierAudits = c.Http.Audits.Count(item => item.ActionId is "model.claude.transmission"
            && item.Outcome != Kora.Core.Auditing.SecurityAuditOutcome.Requested);
        const string original = "Which version applies?";
        var messages = 0;
        c.Http.Respond = request => ClaudeAccountBrokerTests.Fixture.Json(
            request.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
                ? """{"input_tokens":25}"""
                : ++messages == 1 ? observationFirst ? Proposal(VersionProposal) : QuestionProposal()
                : messages == 2 ? observationFirst ? QuestionProposal() : Proposal(VersionProposal)
                : ClaudeMessagesRuntimeTests.Answer);
        var asked = 0;
        var queued = await c.Conversation.SubmitQueuedAsync(target, original, () => true, f.Token, origin: channel,
            questionPresenter: async (request, generation, spec, expiry, _, token) =>
            {
                asked++;
                await f.Store.PublishTrustedSnapshotAsync(request, f.Policy, null, 0, token);
                var question = (await f.Questions.CreateAsync(request, spec, expiry, token)).Question!;
                question.SessionGeneration.Should().Be(generation);
                return new(question, await f.Questions.SubmitAsync(question.Key, new(["option-1"]), channel, token));
            });
        var receipt = (await queued.Completion.WaitAsync(f.Token)).RequireReceipt();
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded,
            "reason: {0}; physical posts: {1}; input bytes: {2}; asked: {3}; observations: {4}",
            receipt.Message.Reason, c.Http.Requests.Count(item => item.Method is "POST") - earlierPosts,
            c.Http.Requests.Where(item => item.Method is "POST").Skip(earlierPosts).Sum(item => item.Body.Length),
            asked, c.Boundary.VersionReads);
        receipt.Message.AssistantResponse?.Body.Should().Be("genuine exact answer");
        receipt.Message.Request.Origin.Should().Be(channel);
        asked.Should().Be(1);
        c.Boundary.VersionReads.Should().Be(1);
        var posts = c.Http.Requests.Where(item => item.Method is "POST").Skip(earlierPosts).ToArray();
        posts.Should().HaveCount(6);
        // The full conversation tool set (including screen tools) is charged against the hosted Claude tool-loop budget.
        posts.Sum(item => item.Body.Length).Should().BeLessThanOrEqualTo(ModelToolProtocol.ClaudeConversationInputUtf8Bytes);
        posts.Should().OnlyContain(item => item.Body.Length <= ModelToolProtocol.ClaudeConversationHistoryRoundUtf8Bytes);
        string? firstInput = null;
        foreach (var post in posts)
        {
            using var json = JsonDocument.Parse(post.Body);
            var input = json.RootElement.GetProperty("messages")[0].GetProperty("content")[0].GetProperty("text").GetString()!;
            firstInput ??= input;
            input.Should().Be(firstInput);
            using var envelope = JsonDocument.Parse(input);
            envelope.RootElement.GetProperty("UserRequest").GetString().Should().Be(original);
            envelope.RootElement.GetProperty("ToolMode").GetInt32().Should().Be((int)ModelToolMode.InteractiveConversation);
            envelope.RootElement.GetProperty("Evidence").GetArrayLength().Should().BePositive();
            // The measured first-round budget admits the earlier whole USER message as well as its ASSISTANT answer.
            var sources = envelope.RootElement.GetProperty("Evidence").EnumerateArray().Select(item =>
            {
                using var source = JsonDocument.Parse(item.GetProperty("Content").GetString()!);
                return (Role: source.RootElement.GetProperty("Role").GetString(),
                    Sequence: source.RootElement.GetProperty("Sequence").GetInt64(),
                    Body: source.RootElement.GetProperty("Body").GetString());
            }).ToArray();
            sources.Should().ContainSingle(source => source.Role == "ASSISTANT")
                .Which.Should().Be(("ASSISTANT", earlier.Message.Sequence, earlier.Message.AssistantResponse!.Body));
        }
        TestContext.Current.TestOutputHelper!.WriteLine("ordinary Claude physical input bytes: {0}",
            posts.Sum(item => item.Body.Length));
        c.Http.Audits.Where(item => item.ActionId is "model.claude.transmission"
            && item.Outcome != Kora.Core.Auditing.SecurityAuditOutcome.Requested).Skip(earlierAudits)
            .Should().HaveCount(6).And.OnlyContain(item => item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded);
        c.Runtime.IsQuiescent.Should().BeTrue(); c.Turns.IsQuiescent.Should().BeTrue();
        WindowsSqliteConversationTests.AuditText(f).Should().NotContain(original).And.NotContain("Which format?")
            .And.NotContain("genuine exact answer");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HostedAnswerCancellationOrDeadlineKeepsPhysicalContinuationOwnedUntilActualJoin(bool cancel)
    {
        using var f = new InteractionStorageFixture();
        f.Time.UseFrozenTimers = true;
        await f.InitializeAsync(); await WindowsSqliteConversationTests.FinishInitial(f);
        await using var c = new Composition(f); await c.InitializeAsync();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var messages = 0;
        c.Http.Send = (request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal))
            { return Task.FromResult(ClaudeAccountBrokerTests.Fixture.Json("""{"input_tokens":25}""")); }
            if (++messages == 1) { return Task.FromResult(ClaudeAccountBrokerTests.Fixture.Json(QuestionProposal())); }
            entered.TrySetResult(); return release.Task;
        };
        var operation = c.Conversation.SubmitClaudeWithClarificationAsync(target, "original question", () => true,
            async (request, _, spec, expiry, _, token) =>
            {
                await f.Store.PublishTrustedSnapshotAsync(request, f.Policy, null, 0, token);
                var initial = (await f.Questions.CreateAsync(request, spec, expiry, token)).Question!;
                return new(initial, await f.Questions.SubmitAsync(initial.Key, new(["option-1"]), RequestOrigin.LocalUi, token));
            }, f.Token);
        try
        {
            (await Task.WhenAny(entered.Task, operation).WaitAsync(f.Token)).Should().BeSameAs(entered.Task);
            if (cancel)
            {
                var running = (await c.Conversation.ReadRunningConversationAsync(target, () => true, f.Token))!;
                (await c.Conversation.CancelRunningConversationAsync(running.Target, () => true, f.Token))
                    .Phase.Should().Be(Kora.Core.Conversation.ConversationExecutionPhase.Cancelling);
            }
            else { c.TurnTime.FireDeadline(HostedTurnAuthorization.MaximumDuration); }
            operation.IsCompleted.Should().BeFalse();
            c.Runtime.IsQuiescent.Should().BeFalse();
            c.Turns.IsQuiescent.Should().BeFalse();
        }
        finally { release.TrySetResult(ClaudeAccountBrokerTests.Fixture.Json(ClaudeMessagesRuntimeTests.Answer)); }
        var receipt = await operation;
        receipt.Message.Outcome.Should().Be(cancel ? ModelTurnOutcome.Cancelled : ModelTurnOutcome.TimedOut);
        receipt.Message.AssistantResponse.Should().BeNull();
        receipt.Task.IsTerminal.Should().BeTrue();
        c.Http.Requests.Count(item => item.Method is "POST").Should().Be(4);
        c.Runtime.IsQuiescent.Should().BeTrue();
        c.Turns.IsQuiescent.Should().BeTrue();
    }

    internal static string QuestionProposal(int selections = 1) => Proposal(
        """{"type":"tool_use","id":"question_1","name":"ask_user","input":{"prompt":"Which format?","options":"""
        + (selections == 0 ? "[]" : """["Compact","Detailed"]""")
        + ""","minimum":1,"maximum":""" + Math.Max(1, selections).ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}");

    [Theory]
    [InlineData(0, RequestOrigin.LocalUi)]
    [InlineData(1, RequestOrigin.ActivatedVoice)]
    [InlineData(2, RequestOrigin.LocalUi)]
    public async Task HostedQuestionUsesCanonicalStoredAnswerAndFourSeparatelyAdmittedPhysicalSends(int selections, RequestOrigin channel)
    {
        using var f = new InteractionStorageFixture();
        f.Time.UseFrozenTimers = true;
        await f.InitializeAsync(); await WindowsSqliteConversationTests.FinishInitial(f);
        await using var c = new Composition(f); await c.InitializeAsync();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        const string original = "  unchanged original\r\nhosted question  ";
        var messages = 0;
        c.Http.Respond = request => ClaudeAccountBrokerTests.Fixture.Json(request.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
            ? """{"input_tokens":25}""" : ++messages == 1 ? QuestionProposal(selections) : ClaudeMessagesRuntimeTests.Answer);

        var asked = 0;
        var receipt = await c.Conversation.SubmitClaudeWithClarificationAsync(target, original, () => true,
            async (request, generation, spec, expiry, _, token) =>
            {
                asked++;
                c.Http.Requests.Count(item => item.Method is "POST").Should().Be(2);
                await f.Store.PublishTrustedSnapshotAsync(request, f.Policy, null, 0, token);
                var initial = (await f.Questions.CreateAsync(request, spec, expiry, token)).Question!;
                initial.SessionGeneration.Should().Be(generation);
                var draft = (await f.Questions.DraftAsync(initial.Key,
                    selections == 0 ? new([], "discarded draft") : new(["option-0"]), channel, token)).Question!;
                var completed = await f.Questions.SubmitAsync(draft.Key,
                    selections == 0 ? new([], "exact stored text") : selections == 1
                        ? new(["option-1"]) : new(["option-0", "option-1"]), channel, token);
                f.Time.Now += TimeSpan.FromSeconds(20);
                return new(initial, completed);
            }, f.Token);
        asked.Should().Be(1);
        receipt.Message.Body.Should().Be(original);
        receipt.Message.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse?.Body.Should().Be("genuine exact answer");
        receipt.Task.IsTerminal.Should().BeTrue();
        var posts = c.Http.Requests.Where(item => item.Method is "POST").ToArray();
        posts.Should().HaveCount(4);
        foreach (var post in posts)
        {
            using var tools = JsonDocument.Parse(post.Body);
            tools.RootElement.GetProperty("tools").GetArrayLength().Should().Be(1);
            tools.RootElement.GetProperty("tools")[0].GetProperty("name").GetString().Should().Be("ask_user");
        }
        {
            using var json = JsonDocument.Parse(posts[2].Body);
            var history = json.RootElement.GetProperty("messages");
            history.GetArrayLength().Should().Be(3);
            history[0].GetProperty("content")[0].GetProperty("text").GetString().Should().Be(original);
            history[1].GetProperty("role").GetString().Should().Be("assistant");
            history[1].GetProperty("content")[0].GetProperty("name").GetString().Should().Be("ask_user");
            var result = history[2].GetProperty("content")[0];
            result.GetProperty("tool_use_id").GetString().Should().Be("question_1");
            using var answer = JsonDocument.Parse(result.GetProperty("content").GetString()!);
            answer.RootElement.GetProperty("channel").GetString().Should().Be(channel.ToString());
            answer.RootElement.GetProperty("choices").GetArrayLength().Should().Be(selections);
            if (selections == 0) { answer.RootElement.GetProperty("text").GetString().Should().Be("exact stored text"); }
            if (selections == 1) { answer.RootElement.GetProperty("choices")[0].GetString().Should().Be("option-1"); }
            answer.RootElement.EnumerateObject().Select(item => item.Name).Should().Equal("kind", "choices", "text", "channel");
        }
        (await f.Store.ReadConversationMessageAsync(f.Request.SessionId, receipt.Message.Request.RequestId, f.Token))
            .Should().Be(receipt.Message);
        c.Boundary.VersionReads.Should().Be(0);
        c.Turns.IsQuiescent.Should().BeTrue(); c.Runtime.IsQuiescent.Should().BeTrue();
        WindowsSqliteConversationTests.AuditText(f).Should().NotContain(original).And.NotContain("exact stored text")
            .And.NotContain("Which format?").And.NotContain("genuine exact answer");
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("draft")]
    [InlineData("foreign-question")]
    [InlineData("foreign-session")]
    [InlineData("foreign-generation")]
    [InlineData("substituted-answer")]
    [InlineData("expired")]
    [InlineData("account-revoked")]
    public async Task InvalidOrRevokedQuestionAnswerNeverCrossesTheHostedContinuationBoundary(string fault)
    {
        using var f = new InteractionStorageFixture();
        f.Time.UseFrozenTimers = true;
        await f.InitializeAsync(); await WindowsSqliteConversationTests.FinishInitial(f);
        await using var c = new Composition(f); await c.InitializeAsync();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        c.Http.Respond = request => ClaudeAccountBrokerTests.Fixture.Json(request.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
            ? """{"input_tokens":25}""" : QuestionProposal());

        var receipt = await c.Conversation.SubmitClaudeWithClarificationAsync(target, "original question", () => true,
            async (request, _, spec, expiry, _, token) =>
            {
                await f.Store.PublishTrustedSnapshotAsync(request, f.Policy, null, 0, token);
                var initial = (await f.Questions.CreateAsync(request, spec, expiry, token)).Question!;
                var completed = fault switch
                {
                    "cancel" => await f.Questions.CancelAsync(initial.Key, token),
                    "draft" => await f.Questions.DraftAsync(initial.Key, new(["option-0"]), RequestOrigin.LocalUi, token),
                    _ => await f.Questions.SubmitAsync(initial.Key, new(["option-1"]), RequestOrigin.LocalUi, token),
                };
                if (fault is "foreign-question")
                { completed = completed with { Question = completed.Question! with { Key = new(request, new(Guid.NewGuid()), completed.Question.Key.Revision) } }; }
                if (fault is "foreign-session")
                { completed = completed with { Question = completed.Question! with { Key = new(HostRequest.Create(RequestOrigin.LocalUi), initial.Key.QuestionId, completed.Question.Key.Revision) } }; }
                if (fault is "foreign-generation")
                { completed = completed with { Question = completed.Question! with { SessionGeneration = new(99) } }; }
                if (fault is "substituted-answer")
                { completed = completed with { Question = completed.Question! with { Draft = new(["option-0"]) } }; }
                if (fault is "expired") { f.Time.Now = expiry; }
                if (fault is "account-revoked") { c.Accounts.Revoke(); }
                return new(initial, completed);
            }, f.Token);
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        receipt.Task.IsTerminal.Should().BeTrue();
        c.Http.Requests.Count(item => item.Method is "POST").Should().Be(2);
        c.Http.Audits.Count(item => item.ActionId is "model.claude.transmission"
            && item.Outcome == Kora.Core.Auditing.SecurityAuditOutcome.Succeeded).Should().Be(2);
        c.Boundary.VersionReads.Should().Be(0);
        c.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData("observation")]
    [InlineData("mixed")]
    [InlineData("repeat")]
    [InlineData("extra-field")]
    [InlineData("duplicate-field")]
    [InlineData("credential")]
    public async Task HostedQuestionCannotBorrowObservationAuthorityMixContentOrRepeat(string fault)
    {
        using var f = new InteractionStorageFixture();
        f.Time.UseFrozenTimers = true;
        await f.InitializeAsync(); await WindowsSqliteConversationTests.FinishInitial(f);
        await using var c = new Composition(f); await c.InitializeAsync();
        var target = await f.Store.ReadMetadataAsync(f.Request.SessionId, f.Token);
        var wire = fault switch
        {
            "observation" => Proposal(VersionProposal),
            "mixed" => QuestionProposal().Replace("\"content\":[", "\"content\":[{\"type\":\"text\",\"text\":\"not final\"},", StringComparison.Ordinal),
            "extra-field" => QuestionProposal().Replace("\"minimum\":1", "\"approved\":true,\"minimum\":1", StringComparison.Ordinal),
            "duplicate-field" => QuestionProposal().Replace("\"minimum\":1", "\"minimum\":1,\"minimum\":1", StringComparison.Ordinal),
            "credential" => QuestionProposal().Replace("Which format?", "api_key=synthetic-only-value", StringComparison.Ordinal),
            _ => QuestionProposal(),
        };
        c.Http.Respond = request => ClaudeAccountBrokerTests.Fixture.Json(request.RequestUri!.AbsolutePath.EndsWith("count_tokens", StringComparison.Ordinal)
            ? """{"input_tokens":25}""" : wire);
        var asks = 0;
        var receipt = await c.Conversation.SubmitClaudeWithClarificationAsync(target, "original question", () => true,
            async (request, _, spec, expiry, _, token) =>
            {
                asks++;
                await f.Store.PublishTrustedSnapshotAsync(request, f.Policy, null, 0, token);
                var initial = (await f.Questions.CreateAsync(request, spec, expiry, token)).Question!;
                return new(initial, await f.Questions.SubmitAsync(initial.Key, new(["option-1"]), RequestOrigin.LocalUi, token));
            }, f.Token);
        receipt.Message.Outcome.Should().NotBe(ModelTurnOutcome.Succeeded);
        receipt.Message.AssistantResponse.Should().BeNull();
        asks.Should().Be(fault is "repeat" ? 1 : 0);
        c.Http.Requests.Count(item => item.Method is "POST").Should().Be(fault is "repeat" ? 4 : 2);
        c.Boundary.VersionReads.Should().Be(0);
    }
}
