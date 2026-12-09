using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AwesomeAssertions;
using Kora.Core.Commands;
using Kora.Core.Hosting;
using Kora.Core.Interaction;
using Kora.Core.Authorization;
using Kora.Core.Network;
using Kora.Application.Mcp;
using Kora.Application.Skills;
using Kora.Definitions.Skills;
using Kora.Core.Mcp;
using Kora.NativeUxFixture;
using Kora.Windows.IntegrationTests.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.Scripts;
using Kora.Core.Scripts;
using Kora.Application.Voice;
using Kora.Windows.Audio;
using Kora.Windows.IntegrationTests.Audio;

namespace Kora.Windows.IntegrationTests;

public sealed partial class NativeQuestionWindowContractTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClipboardVoiceExplanationReturnsOnlyToTheSameCardAndRetiresEarlierApprovalTargets(bool changed)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var f = new InteractionStorageFixture();
            await f.InitializeAsync();
            f.Proposal = new(f.Request, new(Guid.NewGuid()), new(1),
                Kora.Application.Context.ClipboardPermissionSourceUsePolicy.CreateReadBinding(),
                HostOperationEffect.BoundedRead, f.Time.Now.AddMinutes(5));
            await f.PublishAsync();
            var question = (await f.RunAsync(() => f.Authorization.RequestGrantAsync(f.Request,
                new("private clipboard request", QuestionKind.SingleChoice, [new("once", "Once")],
                    purpose: "authorization", sourceId: "clipboard-read"), f.Token))).Question!;
            var model = new NativeQuestionViewModel(question, f.Questions, f.Authorization,
                new(f.Store, f.Time), static () => true, f.Time, NullLogger<NativeQuestionViewModel>.Instance,
                explainClipboardRead: true);
            var before = model.CaptureSpokenToolApproval(static () => true)!;
            var result = await before.ExplainAsync!(RequestOrigin.ActivatedVoice, static () => true);
            result.Outcome.Should().Be(HostInteractionOutcome.Presented);
            model.HasPolicyExplanation.Should().BeTrue();
            model.PolicyExplanationText.Should().Contain("No applicable exact grant").And.NotContain(question.Spec.Text);
            SpokenApprovalReadback.ForPolicyExplanation(question, result.Explanation!).Text.Should().NotContain(question.Spec.Text);
            before.IsCurrent().Should().BeFalse();
            model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
            var explanation = model.CaptureSpokenToolApproval(static () => true, includePolicyExplanation: true)!;
            (await explanation.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true)).Outcome.Should().Be(HostInteractionOutcome.Denied);
            (await explanation.AnswerAsync(new(SpokenApprovalReply.Operation.Once),
                RequestOrigin.ActivatedVoice, static () => true)).Outcome.Should().Be(HostInteractionOutcome.Denied);
            if (changed)
            {
                f.Policy = f.Policy with { IsProtectedCall = true };
                await f.PublishAsync();
            }
            var returned = await explanation.ReturnAsync!(RequestOrigin.ActivatedVoice, static () => true);
            if (changed) { returned.Outcome.Should().Be(HostInteractionOutcome.Denied); }
            else
            {
                returned.Outcome.Should().Be(HostInteractionOutcome.Presented);
                model.HasPolicyExplanation.Should().BeFalse();
                model.Question.Should().BeSameAs(question);
                model.CanSubmit.Should().BeFalse();
                (await before.AnswerAsync(new(SpokenApprovalReply.Operation.Once),
                    RequestOrigin.ActivatedVoice, static () => true)).Outcome.Should().Be(HostInteractionOutcome.Denied);
                model.CaptureSpokenToolApproval(static () => true).Should().NotBeNull();
            }
            f.Count("scoped_grants").Should().Be(0);
            f.Count("session_admissions").Should().Be(0);
            model.Completion.IsCompleted.Should().Be(changed);
            model.Close("Test ended.");
        });
    }

    [Theory]
    [InlineData("script", "answered")]
    [InlineData("program", "answered")]
    [InlineData("website", "answered")]
    [InlineData("script", "stale")]
    [InlineData("script", "speech-refused")]
    public async Task ScriptCardsSpeakOnlyInterpretationAndKeepCompleteNativeReview(string kind, string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            const string source = "Write-Output 'private script marker'";
            var identity = ScriptIdentity.ForModelText("Test model", source, "private model purpose");
            var program = new ScriptAccessRequest(ScriptResource.Create(ScriptResourceKind.Program, @"C:\Private\notes.exe"), ScriptOperation.Run);
            var website = new ScriptAccessRequest(ScriptResource.Create(ScriptResourceKind.WebAddress, "https://example.com"), ScriptOperation.Contact);
            var review = kind is "script"
                ? ScriptPermissionReview.ForScript(fixture.Request, identity, new("Test", source, TimeSpan.FromMinutes(1)), new([program, website], []))
                : ScriptPermissionReview.ForAccess(fixture.Request, "Test", kind is "program" ? program : website, identity);
            fixture.Proposal = review.Proposal;
            await fixture.PublishAsync();
            var question = (await fixture.RunAsync(() =>
                fixture.Authorization.RequestScriptPermissionAsync(review, fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            model.BindReviewText(review.ReviewText);
            model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
            var readback = model.BindScriptReadback(review);
            await model.ReviewAsync();
            model.ReviewText.Should().Contain(review.ReviewText);
            if (kind is "script") { model.ReviewText.Should().Contain(source); }
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            var time = new ReplyUiTime { Now = fixture.Time.Now };
            var playback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var spoken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var listening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            capture.CaptureStateChanged += (_, _) => { if (capture.IsListening) { listening.TrySetResult(); } };
            await using var replies = new HostQuestionVoiceReplyService(fixture.Questions, capture, time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                async (text, eligible, token) =>
                {
                    text.Should().NotContain(source).And.NotContain(@"C:\Private").And.NotContain("private model purpose")
                        .And.NotContain(identity.ContentDigest).And.Contain("Review exact record")
                        .And.Contain("approve once, approve for session, deny").And.NotContain("approve always");
                    eligible().Should().BeTrue();
                    factory.OpenCount.Should().Be(0);
                    spoken.TrySetResult();
                    await playback.Task.WaitAsync(token);
                    if (boundary is "speech-refused") { throw new InvalidOperationException("Synthetic speech policy refusal."); }
                }, NullLogger<HostQuestionVoiceReplyService>.Instance,
                conversationalPreference: () => new ConversationalReplyState(true, 1));
            model.BindVoiceReplies(replies, static () => true);
            var window = CreateWindow(model);
            try
            {
                await ShowAsync(window, model);
                await spoken.Task.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
                fixture.Count("scoped_grants").Should().Be(0);
                if (boundary is "stale") { model.Edit(new(["session"])); }
                playback.TrySetResult();
                if (boundary is "answered")
                {
                    await listening.Task.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
                    native.Transcript("approve once");
                    var result = await model.Completion.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
                    result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                    readback.MatchesScript(question, review).Should().BeTrue();
                    using var connection = fixture.OpenRaw();
                    using var read = connection.CreateCommand();
                    read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                    var json = (string)read.ExecuteScalar()!;
                    using var envelope = JsonDocument.Parse(json);
                    envelope.RootElement.GetProperty("ApprovalAnswerChannel").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
                    json.Should().NotContain(source).And.NotContain("private model purpose");
                }
                await replies.Quiescence;
                if (boundary is not "answered")
                {
                    factory.OpenCount.Should().Be(0);
                    model.Completion.IsCompleted.Should().BeFalse();
                    model.IsEditable.Should().BeTrue();
                    fixture.Count("scoped_grants").Should().Be(0);
                    await model.ReviewAsync();
                    model.ReviewText.Should().Contain(source);
                }
            }
            finally { playback.TrySetResult(); window.Close(); }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WebCardActivationReadsExactDestinationAndOpensOnlyOneVoiceReply(bool timeout)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var address = new Uri("https://example.com/exact?item=42");
            var b = fixture.Proposal.Binding;
            fixture.Proposal = new(fixture.Request, fixture.Proposal.ProposalId, fixture.Proposal.Revision,
                new(WebPageAccessBinding.ActionId, b.SourcePartition, b.SkillId, b.DefinitionDigest,
                    b.DeclaredResourceDigest, b.TrackedContentDigest, b.ImplementationDigest, b.InvocationDigest,
                    b.ResourceDigest, b.IdentityDigest, WebPageAccessBinding.DestinationDigest(address),
                    b.TransformationDigest, b.PolicyRevision), HostOperationEffect.BoundedRead, HostInteractionLifetime.UntilAnswered);
            await fixture.PublishAsync();
            var question = (await fixture.RunAsync(() => fixture.Authorization.PresentWebPageOnceAsync(
                fixture.Request, address, fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            model.BindWebPageReadback(address);
            using var privacy = new ActivatedVoiceRecognitionTests.FakePrivacy();
            var factory = new ActivatedVoiceRecognitionTests.FakeFactory();
            var native = new ActivatedVoiceRecognitionTests.FakeCapture();
            factory.OpenResult.SetResult(native);
            await using var capture = new WindowsVoiceRecognitionService(NullLogger<WindowsVoiceRecognitionService>.Instance,
                privacy, factory, VoiceCaptureLimits.Default);
            var time = new ReplyUiTime { Now = fixture.Time.Now };
            var playback = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var spoken = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var listening = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            capture.CaptureStateChanged += (_, _) => { if (capture.IsListening) { listening.TrySetResult(); } };
            await using var replies = new HostQuestionVoiceReplyService(fixture.Questions, capture, time,
                new ReplyUiDispatcher(), () => new QuestionVoiceAdmission(new("mic", "Synthetic"), 1, 1, 1),
                async (text, eligible, token) =>
                {
                    text.Should().Contain(address.AbsoluteUri).And.Contain("approve once").And.Contain("deny");
                    eligible().Should().BeTrue();
                    factory.OpenCount.Should().Be(0);
                    spoken.TrySetResult();
                    await playback.Task.WaitAsync(token);
                }, NullLogger<HostQuestionVoiceReplyService>.Instance,
                conversationalPreference: () => new ConversationalReplyState(true, 1));
            model.BindVoiceReplies(replies, static () => true);
            var window = CreateWindow(model);
            try
            {
                await ShowAsync(window, model);
                await spoken.Task.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
                playback.SetResult();
                await listening.Task.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
                if (timeout) { time.Now += TimeSpan.FromSeconds(15); time.Timer!.Tick(); }
                else { native.Transcript("approve once"); }
                if (!timeout)
                {
                    var result = await model.Completion.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
                    result.Outcome.Should().Be(HostInteractionOutcome.Approved);
                    result.Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                    result.Question.Key.Request.Origin.Should().Be(RequestOrigin.LocalUi);
                    using var connection = fixture.OpenRaw();
                    using var read = connection.CreateCommand();
                    read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                    using var envelope = JsonDocument.Parse((string)read.ExecuteScalar()!);
                    envelope.RootElement.GetProperty("ApprovalAnswerChannel").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
                }
                await replies.Quiescence;
                await model.TryConversationalReplyAsync();
                factory.OpenCount.Should().Be(1);
                capture.IsCaptureQuiescent.Should().BeTrue();
                if (timeout)
                {
                    model.Completion.IsCompleted.Should().BeFalse();
                    model.IsEditable.Should().BeTrue();
                    fixture.Count("scoped_grants").Should().Be(0);
                }
            }
            finally { playback.TrySetResult(); window.Close(); }
        });
    }

    [Theory]
    [InlineData("launch", SpokenApprovalReply.Operation.Once, false)]
    [InlineData("cleanup", SpokenApprovalReply.Operation.Once, false)]
    [InlineData("launch", SpokenApprovalReply.Operation.Deny, false)]
    [InlineData("cleanup", SpokenApprovalReply.Operation.Deny, false)]
    [InlineData("launch", SpokenApprovalReply.Operation.Once, true)]
    public async Task McpProcessCardsBindRedactedReadbackAndPersistTheActualVoiceChannel(
        string action, SpokenApprovalReply.Operation decision, bool stale)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var identity = new McpConnectionIdentity(new McpStdioEndpoint(@"C:\Installed\server.exe",
                ["--stdio", "private-argument-value"], @"C:\Workspace",
                new Dictionary<string, string>(StringComparer.Ordinal) { ["LANG"] = "private-environment-value" }));
            var review = new McpReview(McpReviewStage.Connection, identity, "Credential-free profile", null, null, null)
            { ProcessAction = action, NativeProcessIdentity = "held-binary-and-directory" };
            static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            var b = fixture.Proposal.Binding;
            fixture.Proposal = new(fixture.Request, fixture.Proposal.ProposalId, fixture.Proposal.Revision,
                new("mcp.process." + action, "mcp", b.SkillId, Hash("connection"), b.DeclaredResourceDigest,
                    b.DeclaredResourceDigest, b.ImplementationDigest, review.InvocationDigest, Hash("connection"),
                    identity.Digest, identity.Digest, b.TransformationDigest, b.PolicyRevision),
                HostOperationEffect.BoundedWrite, HostInteractionLifetime.UntilAnswered);
            await fixture.PublishAsync();
            var question = (await fixture.RunAsync(() => fixture.Authorization.PresentMcpOnceAsync(
                fixture.Request, review, fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
            model.BindMcpReview(review);
            var target = model.CaptureSpokenToolApproval(static () => true)!;
            target.Readback!.Text.Should().Contain("Process action: " + action).And.Contain(identity.Stdio!.Executable)
                .And.Contain(review.NativeProcessIdentity!).And.Contain("Literal argument count (values shown on screen): 2")
                .And.NotContain("private-argument-value").And.NotContain("private-environment-value");
            (await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true))
                .Outcome.Should().Be(HostInteractionOutcome.Presented);
            if (stale) { model.Edit(new(["once"])); }
            var result = await target.AnswerAsync(new(decision), RequestOrigin.ActivatedVoice, static () => true);
            if (stale)
            {
                result.Outcome.Should().Be(HostInteractionOutcome.Denied);
                model.Completion.IsCompleted.Should().BeFalse();
                fixture.Count("scoped_grants").Should().Be(0);
                model.Close("Test ended.");
                return;
            }
            result.Outcome.Should().Be(decision == SpokenApprovalReply.Operation.Deny
                ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
            (await model.Completion).Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            using (var connection = fixture.OpenRaw())
            using (var read = connection.CreateCommand())
            {
                read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                var json = (string)read.ExecuteScalar()!;
                using var envelope = JsonDocument.Parse(json);
                envelope.RootElement.GetProperty("ApprovalAnswerChannel").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
                json.Should().NotContain("private-argument-value").And.NotContain("private-environment-value");
            }
            if (result.Grant is { } grant)
            {
                grant.Scope.Should().Be(OperationGrantScope.Once);
                grant.CreatorChannel.Should().Be(RequestOrigin.ActivatedVoice);
                (await fixture.RunAsync(() => fixture.Authorization.ConsumeAsync(
                    fixture.Request, grant.Id, grant.Revision, fixture.Token))).Outcome.Should().Be(HostInteractionOutcome.Consumed);
            }
        });
    }

    [Theory]
    [InlineData("kora.session.lock", SpokenApprovalReply.Operation.Once, false)]
    [InlineData("kora.computer.shutdown", SpokenApprovalReply.Operation.Session, false)]
    [InlineData("kora.computer.restart", SpokenApprovalReply.Operation.Always, false)]
    [InlineData("kora.session.lock", SpokenApprovalReply.Operation.Deny, false)]
    [InlineData("kora.session.lock", SpokenApprovalReply.Operation.Once, true)]
    public async Task BundledCardRequiresBoundReadbackAndAuditsTheActualVoiceChannel(
        string packageId, SpokenApprovalReply.Operation decision, bool stale)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var script = EmbeddedFixedActionCatalogue.Resolve(EmbeddedSkillCatalogue.Load().Packages.Single(package =>
                string.Equals(package.Manifest.Id, packageId, StringComparison.Ordinal)));
            fixture.Proposal = new(fixture.Request, fixture.Proposal.ProposalId, fixture.Proposal.Revision,
                BundledActionBinding.Create(script, new string('a', 64), new string('b', 64)),
                HostOperationEffect.BoundedWrite, HostInteractionLifetime.UntilAnswered);
            await fixture.PublishAsync();
            var question = (await fixture.RunAsync(() => fixture.Authorization.RequestGrantAsync(
                fixture.Request, new("Grant this fixed package?", QuestionKind.SingleChoice,
                    [new("once", "Once"), new("session", "This session"), new("perpetual", "Always")],
                    purpose: "authorization", sourceId: "bundled-fixed-script"), fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), () => true, fixture.Time, NullLogger<NativeQuestionViewModel>.Instance);
            model.CaptureSpokenToolApproval(() => true).Should().BeNull();
            model.BindBundledScriptReadback(script);
            var target = model.CaptureSpokenToolApproval(() => true)!;
            target.Readback!.Text.Should().Contain(script.Package.Manifest.Name)
                .And.Contain("Fixed action: " + script.Action)
                .And.Contain(script.Package.Manifest.EntryPoint);
            foreach (var file in script.Package.Files)
            { target.Readback.Text.Should().Contain(file.Name).And.Contain(file.Digest).And.NotContain(file.Text); }
            if (stale) { model.Edit(new(["session"])); }
            var result = await target.AnswerAsync(new(decision), RequestOrigin.ActivatedVoice, () => true);
            if (stale)
            {
                result.Outcome.Should().Be(HostInteractionOutcome.Denied);
                model.Completion.IsCompleted.Should().BeFalse();
                fixture.Count("scoped_grants").Should().Be(0);
                model.Close("Test ended.");
                return;
            }
            result.Outcome.Should().Be(decision == SpokenApprovalReply.Operation.Deny
                ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
            (await model.Completion).Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            using var connection = fixture.OpenRaw();
            using var read = connection.CreateCommand();
            read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
            var json = (string)read.ExecuteScalar()!;
            using var envelope = JsonDocument.Parse(json);
            envelope.RootElement.GetProperty("ApprovalAnswerChannel").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
            foreach (var file in script.Package.Files) { json.Should().NotContain(file.Text); }
        });
    }

    [Theory]
    [InlineData(McpReviewStage.ToolSelection, SpokenApprovalReply.Operation.Session)]
    [InlineData(McpReviewStage.Invocation, SpokenApprovalReply.Operation.Once)]
    [InlineData(McpReviewStage.Invocation, SpokenApprovalReply.Operation.Always)]
    [InlineData(McpReviewStage.Invocation, SpokenApprovalReply.Operation.Deny)]
    [InlineData(McpReviewStage.ResultContinuation, SpokenApprovalReply.Operation.Once)]
    [InlineData(McpReviewStage.ResultContinuation, SpokenApprovalReply.Operation.Deny)]
    public async Task McpCapabilityCardsBindReadbackAndPersistTheActualVoiceChannel(
        McpReviewStage stage, SpokenApprovalReply.Operation decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var capability = new McpCapability(McpCapabilityKind.Prompt, "reference", "Reference prompt", "{}");
            var identity = new McpConnectionIdentity(new McpAccountReference(Guid.NewGuid(), new(1), Guid.NewGuid(),
                new(new Uri("https://example.com/mcp"))));
            var review = new McpReview(stage, identity, "Synthetic account", capability.Id, capability.DefinitionJson,
                """{"query":"private-argument-value"}""")
            {
                Capability = capability,
                ContentContinuation = stage == McpReviewStage.ResultContinuation
                    ? new(capability, new([new("complete private content", "data://item", "text/plain", "user")]),
                        DateTimeOffset.UnixEpoch, "Original task", "Conversation", RequestOrigin.LocalUi, 1)
                    : null,
            };
            static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            var b = fixture.Proposal.Binding;
            fixture.Proposal = new(fixture.Request, fixture.Proposal.ProposalId, fixture.Proposal.Revision,
                new("mcp.read-only", "mcp", b.SkillId, Hash(review.InputSchema!), b.DeclaredResourceDigest,
                    b.DeclaredResourceDigest, b.ImplementationDigest, review.InvocationDigest, Hash(review.ToolName!),
                    identity.Digest, identity.Account!.Destination.Digest, b.TransformationDigest, b.PolicyRevision),
                HostOperationEffect.BoundedRead, HostInteractionLifetime.UntilAnswered);
            await fixture.PublishAsync();
            var question = (await fixture.RunAsync(() => fixture.Authorization.PresentMcpOnceAsync(
                fixture.Request, review, fixture.Token))).Question!;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time,
                NullLogger<NativeQuestionViewModel>.Instance);
            model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
            model.BindMcpReview(review);
            var target = model.CaptureSpokenToolApproval(static () => true)!;
            target.Readback!.Text.Should().Contain("Capability: Prompt Reference prompt").And.NotContain("private-argument-value");
            if (stage == McpReviewStage.ResultContinuation)
            {
                target.Readback.Text.Should().NotContain("complete private content").And.NotContain("data://item")
                    .And.NotContain("Template role: user").And.Contain("Result size:").And.Contain("Text blocks:")
                    .And.Contain("Once only. The complete result is shown on screen and will not be spoken.");
                review.NativeText.Should().Contain("complete private content").And.Contain("data://item");
            }
            (await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true))
                .Outcome.Should().Be(HostInteractionOutcome.Presented);
            var result = await target.AnswerAsync(new(decision), RequestOrigin.ActivatedVoice, static () => true);
            result.Outcome.Should().Be(decision == SpokenApprovalReply.Operation.Deny
                ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
            (await model.Completion).Question!.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
            using var connection = fixture.OpenRaw();
            using var read = connection.CreateCommand();
            read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
            var json = (string)read.ExecuteScalar()!;
            using var envelope = JsonDocument.Parse(json);
            envelope.RootElement.GetProperty("ApprovalAnswerChannel").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
            json.Should().NotContain("private-argument-value").And.NotContain("complete private content");
        });
    }

    [Fact]
    public async Task WebApprovalRequiresBoundReadbackAndManualEditRetiresItsCapturedReply()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var native = new NativeUxFixtureSession(Path.GetFullPath("."), silentCaption: true);
            await native.InitializeAsync();
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var address = new Uri("https://example.com/exact?item=42");
            var b = fixture.Proposal.Binding;
            fixture.Proposal = new(fixture.Request, fixture.Proposal.ProposalId, fixture.Proposal.Revision,
                new(WebPageAccessBinding.ActionId,
                b.SourcePartition, b.SkillId, b.DefinitionDigest, b.DeclaredResourceDigest, b.TrackedContentDigest,
                b.ImplementationDigest, b.InvocationDigest, b.ResourceDigest, b.IdentityDigest,
                WebPageAccessBinding.DestinationDigest(address), b.TransformationDigest, b.PolicyRevision),
                HostOperationEffect.BoundedRead, HostInteractionLifetime.UntilAnswered);
            await fixture.PublishAsync();
            var question = (await fixture.RunAsync(() => fixture.Authorization.PresentWebPageOnceAsync(
                fixture.Request, address, fixture.Token))).Question!;
            fixture.Time.Now = fixture.Time.Now.AddHours(1);
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time,
                NullLogger<NativeQuestionViewModel>.Instance);
            model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
            model.BindWebPageReadback(address);
            var target = model.CaptureSpokenToolApproval(static () => true)!;
            target.Readback!.Text.Should().Contain(address.AbsoluteUri).And.Contain("Host: example.com");
            model.Edit(new(["once"]));
            (await target.AnswerAsync(new(SpokenApprovalReply.Operation.Once), RequestOrigin.ActivatedVoice,
                static () => true)).Outcome.Should().Be(HostInteractionOutcome.Denied);
            fixture.Count("scoped_grants").Should().Be(0);
            model.Completion.IsCompleted.Should().BeFalse();
            var window = new ResponseWindow(native.Main);
            window.Show();
            window.Activate();
            try
            {
                var view = await ShowInlineAsync(window, model);
                view.FindControl<Button>("ReviewQuestion")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await view.InteractionOperation;
                Dispatcher.UIThread.RunJobs();
                model.CanSubmit.Should().BeTrue(model.Status);
                await model.SubmitAsync();
                var accepted = await model.Completion;
                accepted.Outcome.Should().Be(HostInteractionOutcome.Approved);
                accepted.Question!.AnswerChannel.Should().Be(RequestOrigin.LocalUi);
                fixture.Count("scoped_grants").Should().Be(1);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData(SpokenApprovalReply.Operation.Once)]
    [InlineData(SpokenApprovalReply.Operation.Session)]
    [InlineData(SpokenApprovalReply.Operation.Always)]
    [InlineData(SpokenApprovalReply.Operation.Deny)]
    public async Task ExactNativeApprovalVoiceAnswerCompletesAndAuditsItsActualChannel(SpokenApprovalReply.Operation decision)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var question = await fixture.PresentAsync();
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time,
                NullLogger<NativeQuestionViewModel>.Instance);
            var window = CreateWindow(model);
            try
            {
                await ShowAsync(window, model);
                var target = model.CaptureSpokenToolApproval(static () => true)!;
                (await target.ReviewAsync(RequestOrigin.ActivatedVoice, static () => true))
                    .Outcome.Should().Be(HostInteractionOutcome.Presented);
                var result = await target.AnswerAsync(new(decision), RequestOrigin.ActivatedVoice, static () => true);
                result.Outcome.Should().Be(decision == SpokenApprovalReply.Operation.Deny
                    ? HostInteractionOutcome.Cancelled : HostInteractionOutcome.Approved);
                model.Completion.IsCompletedSuccessfully.Should().BeTrue();
                model.Question.AnswerChannel.Should().Be(RequestOrigin.ActivatedVoice);
                if (decision == SpokenApprovalReply.Operation.Always)
                {
                    result.Grant!.Scope.Should().Be(OperationGrantScope.Perpetual);
                    fixture.Count("perpetual_grants").Should().Be(1);
                    fixture.Count("scoped_grants").Should().Be(0);
                }
                model.CaptureSpokenToolApproval(static () => true).Should().BeNull();
                fixture.Request.Origin.Should().Be(RequestOrigin.LocalUi);
                using (var connection = fixture.OpenRaw())
                using (var read = connection.CreateCommand())
                {
                    read.CommandText = "SELECT envelope FROM security_audit_events ORDER BY sequence DESC LIMIT 1;";
                    using var envelope = JsonDocument.Parse((string)read.ExecuteScalar()!);
                    var audit = envelope.RootElement;
                    audit.GetProperty("ApprovalAnswerChannel").GetInt32().Should().Be((int)RequestOrigin.ActivatedVoice);
                    audit.GetProperty("Request").GetProperty("Origin").GetInt32().Should().Be((int)RequestOrigin.LocalUi);
                    audit.TryGetProperty("DetailsAnswerChannel", out _).Should().BeFalse();
                }
                fixture.Reopen();
                await fixture.Store.InitializeAsync(fixture.Token);
            }
            finally { window.Close(); }
        });
    }

    [Theory]
    [InlineData("call")]
    [InlineData("expired")]
    [InlineData("manual-edit")]
    [InlineData("ownership")]
    public async Task NativeApprovalReplyRefusalRetainsTheExactCardWithoutAGrant(string boundary)
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var question = await fixture.PresentAsync();
            var current = true;
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time,
                NullLogger<NativeQuestionViewModel>.Instance);
            var target = model.CaptureSpokenToolApproval(() => current)!;
            switch (boundary)
            {
                case "call":
                    fixture.Policy = fixture.Policy with { IsProtectedCall = true, AllowSpokenApprovalsDuringCalls = false };
                    await fixture.PublishAsync();
                    break;
                case "expired": fixture.Time.Now = question.ExpiresAt; break;
                case "manual-edit": model.Edit(new(["session"])); break;
                case "ownership": current = false; break;
            }
            var result = await target.AnswerAsync(new(SpokenApprovalReply.Operation.Once),
                RequestOrigin.ActivatedVoice, static () => true);
            result.Outcome.Should().Be(HostInteractionOutcome.Denied);
            model.Completion.IsCompleted.Should().BeFalse();
            fixture.Count("scoped_grants").Should().Be(0);
            model.Question.Should().BeSameAs(question);
            model.Close("Synthetic test complete.");
        });
    }

    [Fact]
    public async Task SpokenApprovalPresentationFailureJoinsItsOperationWithoutCreatingAGrant()
    {
        await HeadlessSession.RunAsync(async () =>
        {
            using var fixture = new InteractionStorageFixture();
            await fixture.InitializeAsync();
            var question = await fixture.PresentAsync();
            var model = new NativeQuestionViewModel(question, fixture.Questions, fixture.Authorization,
                new(fixture.Store, fixture.Time), static () => true, fixture.Time,
                NullLogger<NativeQuestionViewModel>.Instance);
            var target = model.CaptureSpokenToolApproval(static () => true)!;
            var notifications = 0;
            model.PropertyChanged += (_, _) =>
            {
                if (++notifications == 1) { throw new IOException("Synthetic presentation failure"); }
            };
            Func<Task> answer = () => target.AnswerAsync(new(SpokenApprovalReply.Operation.Once),
                RequestOrigin.ActivatedVoice, static () => true);
            await answer.Should().ThrowAsync<IOException>();
            await model.OperationQuiescence.WaitAsync(TimeSpan.FromSeconds(5), fixture.Token);
            Func<Task> completion = () => model.Completion;
            await completion.Should().ThrowAsync<IOException>();
            fixture.Count("scoped_grants").Should().Be(0);
        });
    }
}
