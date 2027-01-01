using System.Net;
using System.Text;
using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Windows.Dependencies;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed partial class CopilotSdkTurnRuntimeTests
{
    private static CopilotFinalRequestHandler Handler(Fixture fixture)
    {
#pragma warning disable MCPSDK001 // Invoke the installed client-global HTTP callback without a runtime or network.
        return fixture.Options!.Models.RequestHandler.Should().BeOfType<CopilotFinalRequestHandler>().Which;
#pragma warning restore MCPSDK001
    }

    private static async Task ReadStartupAsync(Fixture fixture, string path, CancellationToken token,
        Action<HttpRequestMessage>? configure = null, string? session = null, string? parent = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.githubcopilot.com" + path)
        { Headers = { Authorization = new("Bearer", "synthetic-service-bearer") } };
        request.Headers.Add("X-Unreviewed", "not-for-the-service");
        configure?.Invoke(request);
        using var response = await Handler(fixture).SendFinalAsync(request, session, parent, request.RequestUri!.AbsoluteUri, token);
        response.EnsureSuccessStatusCode();
    }

    internal static void RequireCatalogue(Fixture fixture)
    {
        fixture.Client.BeforeAuthenticate = token => ReadStartupAsync(fixture, "/meta", token);
        fixture.Client.BeforeModels = token => ReadStartupAsync(fixture, "/v1/models", token);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task First_post_timing_excludes_catalogue_reads_and_review_and_requires_reaching_review(bool cancel)
    {
        var clock = new SdkWaitClock();
        var fixture = new Fixture(time: clock);
        using var root = fixture.Root();
        using var timings = new ModelDispatchMeasurements();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        RequireCatalogue(fixture);
        var post = fixture.Client.BeforeSend;
        fixture.Client.BeforeSend = async token =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(11));
            if (cancel) { await cancellation.CancelAsync(); }
            await post(token);
        };
        fixture.Review = _ =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(17));
            return ValueTask.FromResult(true);
        };

        var result = await fixture.Run(cancellation.Token);

        result.Outcome.Should().Be(cancel ? ModelTurnOutcome.Cancelled : ModelTurnOutcome.Succeeded);
        fixture.Network.Sends.Should().Be(cancel ? 2 : 3);
        var samples = timings.Read(fixture.Request).Where(item =>
            item.Stage is "CopilotSdkSendToHandlerEntry" or "CopilotHandlerEntryToReview");
        if (cancel) { samples.Should().BeEmpty(); }
        else
        {
            samples.Should().Equal(("CopilotSdkSendToHandlerEntry", "Completed", 11d),
                ("CopilotHandlerEntryToReview", "Completed", 0d));
        }
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Startup_timing_includes_the_linked_policy_callback_but_not_the_answer(bool tools, bool allowed)
    {
        var clock = new SdkWaitClock();
        var fixture = new Fixture(time: clock);
        using var root = fixture.Root();
        using var timings = new ModelDispatchMeasurements();
        fixture.Client.BeforeModels = token =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(11));
            return ReadStartupAsync(fixture, "/models", token);
        };
        fixture.Current = _ =>
        {
            clock.Advance(TimeSpan.FromMilliseconds(3));
            return ValueTask.FromResult(allowed);
        };
        if (tools)
        {
            await using var transport = await new ToolScenario(fixture, 0, "json").Open();
            transport.Should().NotBeNull();
        }
        else { (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.DeniedEgress); }
        fixture.Client.Sent.Should().BeFalse();
        fixture.Network.Sends.Should().Be(allowed ? 1 : 0);
        var samples = timings.Read(fixture.Request);
        samples.Last().Should().Be(("CopilotSdkStartupInclusive", allowed ? "Completed" : "Failed", allowed ? 23d : 14d));
        samples.Where(item => item.Stage is "CopilotStartupCheckInclusive").Select(item => item.Duration)
            .Should().Equal(allowed ? [6d, 6d] : [3d]);
        samples[..^1].Should().OnlyContain(item =>
            item.Stage == "CopilotPermissionRead" && item.Outcome == "Completed" && item.Duration == 0
            || item.Stage == "CopilotStartupCheckInclusive" && item.Outcome == (allowed ? "Completed" : "Failed"));
    }

    [Theory]
    [InlineData("GitHubCopilotCLI/1.0.129", "GitHubCopilotCLI/1.0.129")]
    [InlineData("copilot/1.0.129 (win32) term/unknown", "copilot/1.0.129")]
    public async Task Turn_catalogue_preserves_the_SDK_client_identity_but_not_unrelated_headers(string agent, string product)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        fixture.Client.BeforeModels = token => ReadStartupAsync(fixture, "/models", token, request =>
        {
            request.Headers.Add("Copilot-Integration-Id", "copilot-sdk");
            request.Headers.Add("Editor-Version", "copilot-cli/1.0.129");
            request.Headers.Add("X-GitHub-Api-Version", "2026-08-01");
            request.Headers.UserAgent.ParseAdd(agent);
            request.Headers.Add("Editor-Plugin-Version", "private-text/1.0.0");
            request.Headers.Add("X-Request-Id", "private-request");
        });
        fixture.Network.Respond = (request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                request.Headers.Select(header => header.Key).Should().BeEquivalentTo(
                    "Authorization", "Connection", "Copilot-Integration-Id", "Editor-Version", "User-Agent", "X-GitHub-Api-Version");
                request.Headers.GetValues("Copilot-Integration-Id").Should().Equal("copilot-sdk");
                request.Headers.GetValues("Editor-Version").Should().Equal("copilot-cli/1.0.129");
                request.Headers.GetValues("X-GitHub-Api-Version").Should().Equal("2026-08-01");
                request.Headers.UserAgent.ToString().Should().Be(product);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(fixture.Network.Body, Encoding.UTF8, fixture.Network.MediaType) });
        };
        var scenario = new ToolScenario(fixture, 0, "json");
        await using var transport = await scenario.Open();
        scenario.Reviews.Should().Be(0);
        var result = await transport!.CompleteAsync(scenario.Request([]), Token);
        result.Outcome.Should().Be(ModelTurnOutcome.Succeeded);
        scenario.Reviews.Should().Be(1);
        fixture.Network.Sends.Should().Be(2);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Startup_reads_neither_authorize_nor_charge_the_exact_answer_send(bool stream, bool approve)
    {
        var fixture = new Fixture(stream ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi) { ToolMode = ModelToolMode.None };
        using var root = fixture.Root();
        fixture.Client.BeforeAuthenticate = token => ReadStartupAsync(fixture, "/meta", token, request =>
        {
            request.Headers.Add("X-GitHub-Api-Version", "2026-08-01");
            request.Headers.Add("X-GitHub-Api-Version", "2026-09-01");
        });
        fixture.Client.BeforeModels = token => ReadStartupAsync(fixture, "/v1/models", token, request =>
        {
            request.Headers.Add("Copilot-Integration-Id", "unrecognized-client");
            request.Headers.Add("Editor-Version", "copilot-cli/1.0.129");
            request.Headers.Add("Editor-Version", "copilot-cli/1.0.130");
            request.Headers.Add("X-GitHub-Api-Version", "2026-08-01 private-text");
            request.Headers.UserAgent.ParseAdd("unrecognized/1.0.129 (private-comment)");
        });
        var reads = new List<string>();
        byte[]? reviewed = null;
        byte[]? transmitted = null;
        var visible = new List<string>();
        fixture.Network.Respond = async (request, token) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                request.Content.Should().BeNull();
                request.Headers.Select(header => header.Key).Should().BeEquivalentTo("Authorization", "Connection");
                request.Headers.Authorization!.Parameter.Should().Be("synthetic-service-bearer");
                reads.Add(request.RequestUri!.AbsolutePath);
            }
            else
            {
                request.Method.Should().Be(HttpMethod.Post);
                transmitted = await request.Content!.ReadAsByteArrayAsync(token);
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        ValueTask<bool> Review(CopilotTransmission transmission, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            reads.Should().Equal("/meta", "/v1/models");
            transmission.Profile.Should().Be(fixture.Profile);
            transmission.Provenance.Should().BeSameAs(fixture.Provenance);
            transmission.Destination.AbsoluteUri.Should().Be("https://api.githubcopilot.com/chat/completions");
            reviewed.Should().BeNull();
            reviewed = transmission.Body.ToArray();
            return ValueTask.FromResult(approve);
        }
        fixture.Client.Stream = async (publish, token) =>
        {
            await publish(0, "visible answer", token);
            return "visible answer";
        };
        var result = stream
            ? await fixture.Runtime.RunWithAnswerAsync(fixture.Provenance, fixture.Profile, fixture.Context, fixture.Current,
                fixture.Tool, Review, (update, _) => { visible.Add(update.Answer); return ValueTask.CompletedTask; }, Token)
            : await fixture.Runtime.RunAsync(fixture.Provenance, fixture.Profile, fixture.Context, fixture.Current,
                fixture.Tool, Review, Token);
        reviewed.Should().NotBeNull();
        Encoding.UTF8.GetString(reviewed!).Should().Contain("original-session-request");
        if (approve) { transmitted.Should().Equal(reviewed!); }
        else { transmitted.Should().BeNull(); }
        result.Outcome.Should().Be(approve ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.DeniedEgress);
        result.Answer.Should().Be(!approve ? null : stream ? "visible answer" : "genuine-sdk-boundary-answer");
        visible.Should().Equal(stream ? ["visible answer"] : []);
        Handler(fixture).ModelCalls.Should().Be(approve ? 1 : 0);
        Handler(fixture).HasSuccessfulTransmission.Should().Be(approve);
        fixture.Network.Sends.Should().Be(approve ? 3 : 2);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tool_turn_catalogue_is_not_a_tool_exchange_or_review(bool approve)
    {
        var fixture = new Fixture();
        using var root = fixture.Root();
        RequireCatalogue(fixture);
        var scenario = new ToolScenario(fixture, 0, "json") { Fault = approve ? null : "denied-send" };
        await using var transport = await scenario.Open();
        scenario.Reviews.Should().Be(0);
        Handler(fixture).ModelCalls.Should().Be(0);
        Handler(fixture).HasSuccessfulTransmission.Should().BeFalse();
        var result = await transport!.CompleteAsync(scenario.Request([]), Token);
        result.Outcome.Should().Be(approve ? ModelTurnOutcome.Succeeded : ModelTurnOutcome.DeniedEgress);
        if (approve) { result.Message.Should().BeOfType<ModelFinalResponse>().Which.Answer.Should().Be("bounded-answer"); }
        else { result.Message.Should().BeNull(); }
        scenario.Reviews.Should().Be(1);
        Handler(fixture).ModelCalls.Should().Be(approve ? 1 : 0);
        fixture.Network.Sends.Should().Be(approve ? 3 : 2);
    }

    [Theory]
    [InlineData("query")]
    [InlineData("foreign-host")]
    [InlineData("host-header")]
    [InlineData("body")]
    [InlineData("cookie")]
    [InlineData("api-key")]
    [InlineData("missing-token")]
    [InlineData("foreign-session")]
    [InlineData("parent")]
    [InlineData("inference")]
    [InlineData("early-post")]
    [InlineData("scheduled")]
    [InlineData("system")]
    [InlineData("post-startup")]
    public async Task Startup_is_not_a_general_or_background_transport(string fault)
    {
        var fixture = new Fixture(fault switch
        {
            "scheduled" => RequestOrigin.Scheduled, "system" => RequestOrigin.HostSystem, _ => RequestOrigin.LocalUi,
        });
        using var root = fixture.Root();
        var reviews = 0;
        fixture.Review = _ => { reviews++; return ValueTask.FromResult(true); };
        Task Attempt(CancellationToken token) => ReadStartupAsync(fixture, fault switch
        {
            "query" => "/models?q=1", "inference" or "early-post" => "/responses", _ => "/models",
        }, token, request =>
        {
            switch (fault)
            {
                case "foreign-host": request.RequestUri = new("https://invalid.example/models"); break;
                case "host-header": request.Headers.Host = "invalid.example"; break;
                case "body": request.Content = new StringContent("not metadata"); break;
                case "cookie": request.Headers.Add("Cookie", "x=y"); break;
                case "api-key": request.Headers.Add("X-Api-Key", "x"); break;
                case "missing-token": request.Headers.Authorization = null; break;
                case "early-post":
                    request.Method = HttpMethod.Post;
                    request.Content = new StringContent("""{"model":"model-1"}""");
                    break;
            }
        }, fault is "foreign-session" ? "other" : fault is "early-post" or "post-startup"
            ? fixture.Provenance.Turn.Value.ToString("D") : null, fault is "parent" ? "agent" : null);
        if (fault is "post-startup") { fixture.Client.BeforeSend = Attempt; }
        else { fixture.Client.BeforeModels = Attempt; }
        (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.DeniedEgress);
        fixture.Network.Sends.Should().Be(0);
        reviews.Should().Be(0);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, "host")]
    [InlineData(true, "account")]
    [InlineData(false, "expired")]
    [InlineData(true, "response")]
    [InlineData(false, "permission")]
    public async Task Revocation_during_startup_prevents_model_dispatch(bool tools, string fault)
    {
        var clock = new SdkWaitClock();
        var fixture = new Fixture(time: clock);
        using var root = fixture.Root();
        var current = true;
        fixture.Current = _ =>
        {
            if (fault is "permission") { fixture.PermissionRevision = new(fixture.PermissionRevision.Value + 1); }
            return ValueTask.FromResult(current);
        };
        fixture.Client.BeforeModels = token =>
        {
            if (fault is "host") { current = false; }
            if (fault is "account") { fixture.AccountAvailable = false; }
            if (fault is "expired") { clock.Advance(TimeSpan.FromMinutes(11)); }
            return ReadStartupAsync(fixture, "/models", token);
        };
        fixture.Network.Respond = (_, _) =>
        {
            current = false;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        };
        if (tools)
        {
            await using var transport = await new ToolScenario(fixture, 0, "json").Open();
            transport.Should().BeNull();
        }
        else { (await fixture.Run(Token)).Outcome.Should().Be(ModelTurnOutcome.DeniedEgress); }
        fixture.Network.Sends.Should().Be(fault is "response" ? 1 : 0);
        fixture.Client.Sent.Should().BeFalse();
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }

    [Theory]
    [InlineData(false, "ready")]
    [InlineData(true, "ready")]
    [InlineData(false, "cancel")]
    [InlineData(true, "cancel")]
    [InlineData(false, "unavailable")]
    [InlineData(true, "unavailable")]
    public async Task Inference_and_shutdown_join_a_detached_startup_read(bool tools, string state)
    {
        var fixture = new Fixture();
        if (state is "unavailable") { fixture.Client.Models = []; }
        using var root = fixture.Root();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? outstanding = null;
        var readCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Network.Respond = async (request, _) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                entered.SetResult();
                await release.Task.WaitAsync(Token);
            }
            return new HttpResponseMessage(HttpStatusCode.OK);
        };
        fixture.Client.BeforeModels = token =>
        {
            token.Register(() => readCancelled.TrySetResult());
            outstanding = ReadStartupAsync(fixture, "/models", token);
            return Task.CompletedTask;
        };
        async Task Run()
        {
            if (tools)
            {
                await using var transport = await new ToolScenario(fixture, 0, "json").Open(cancellation.Token);
                if (state is "unavailable") { transport.Should().BeNull(); }
                else { transport.Should().NotBeNull(); }
            }
            else
            {
                var result = await fixture.Run(cancellation.Token);
                result.Outcome.Should().Be(state switch
                {
                    "cancel" => ModelTurnOutcome.Cancelled,
                    "unavailable" => ModelTurnOutcome.Unavailable,
                    _ => ModelTurnOutcome.Succeeded,
                });
            }
        }
        var running = Run();
        await entered.Task.WaitAsync(Token);
        if (state is "cancel") { await cancellation.CancelAsync(); }
        try
        {
            running.IsCompleted.Should().BeFalse();
            fixture.Runtime.IsQuiescent.Should().BeFalse();
            fixture.Client.Sent.Should().BeFalse();
            fixture.Client.Stops.Should().Be(0);
            // Shutdown marks the turn closed before it cancels the read. Release the response only after
            // cancellation so the read deterministically observes it, rather than racing the liveness recheck.
            if (state is not "ready") { await readCancelled.Task.WaitAsync(Token); }
        }
        finally { release.TrySetResult(); }
        if (state is not "ready") { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => outstanding!); }
        else { await outstanding!; }
        if (state is "cancel" && tools) { await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running); }
        else { await running; }
        fixture.Client.Stops.Should().Be(1);
        fixture.Runtime.IsQuiescent.Should().BeTrue();
    }
}
