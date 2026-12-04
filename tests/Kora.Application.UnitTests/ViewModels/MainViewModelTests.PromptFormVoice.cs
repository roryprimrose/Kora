using System.Reflection;

using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Application.ViewModels;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task PromptFormPendingOperationCannotBeReenteredOrReplayItsCallback()
    {
        var f = new Fixture();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        f.ViewModel.BindPromptFormCommands(new(() => true, async (_, _, _, _) =>
        {
            calls++;
            entered.SetResult();
            await release.Task;
            return "Complete";
        }));
        var first = f.RunAsync("prompt form preview");
        await entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            await f.ViewModel.ExecutePromptFormVoiceCommandAsync(new(PromptFormVoiceCommand.Operation.Confirm),
                "prompt form confirm", SecurityAuditInitiator.TypedCommand);
            f.ViewModel.Transcript.Should().Contain("refused");
            calls.Should().Be(1);
        }
        finally { release.SetResult(); await first; }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("voice")]
    [InlineData("unrelated")]
    [InlineData("source")]
    [InlineData("privacy")]
    [InlineData("call")]
    [InlineData("owner")]
    public async Task PromptFormControlLifetimeExemptsOnlyTheCurrentOwnedForm(string boundary)
    {
        var f = await ReplyHostAsync();
        var source = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
            "---\nkora-format: 2\nname: example\ndescription: Test\n---\nRequest ${input:topic}", false),
            ArtifactKind.Prompt, "kora-profile", "example").Definition with { OwnedInstructionRevision = "exact-native-revision" };
        f.ArtifactCatalogue.Publish([source]);
        f.ViewModel.BindOwnedInstructionFreshness(_ => Task.FromResult(true));
        PromptParameterDraft? draft = null;
        var owner = true;
        f.ViewModel.BindPromptFormCommands(new(() => owner, (_, _, _, _) => Task.FromResult("Preview complete")));
        f.ViewModel.PromptPreparationRequested += proposed => { draft = proposed; return Task.CompletedTask; };
        await f.RaiseActivatedTranscriptAsync("Kora, use example", 1);
        using (draft)
        {
            draft.Should().NotBeNull();
            draft!.SetValue("topic", "private field");
            await draft.Preview(f.ViewModel.IsPromptSourceCurrent, TestContext.Current.CancellationToken);
            f.ViewModel.CommandText = "prompt form preview";
            draft.CanUse.Should().BeTrue();
            switch (boundary)
            {
                case "typed": await f.RunAsync("prompt form preview"); break;
                case "voice": await f.RaiseActivatedTranscriptAsync("Kora, prompt form preview", 1); break;
                case "unrelated": await f.RaiseActivatedTranscriptAsync("Kora, what version are you running", 1); break;
                case "source": f.ArtifactCatalogue.Publish([source with { }]); break;
                case "privacy": f.Session.IsUnlocked = false; break;
                case "call": f.CallState.SetState(CallState.Active); break;
                case "owner": owner = false; break;
            }
            draft.CanUse.Should().Be(boundary is "typed" or "voice");
        }
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PromptFormDispatchPreservesOriginalChannelAndUsesTheExactSpeechPolicy(bool voice)
    {
        var f = voice ? await ReplyHostAsync() : new Fixture();
        var calls = 0;
        f.ViewModel.BindPromptFormCommands(new(() => true, async (command, origin, current, speak) =>
        {
            command.Action.Should().Be(PromptFormVoiceCommand.Operation.Preview);
            origin.Should().Be(voice ? RequestOrigin.ActivatedVoice : RequestOrigin.LocalUi);
            HostActivity.RequireCurrent().Request.Origin.Should().Be(origin);
            current().Should().BeTrue();
            if (voice) { await speak("Whole expanded request, without truncation.", current, CancellationToken.None); }
            calls++;
            return "Complete exact preview.";
        }));
        f.ViewModel.IsChatCommand("Kora, prompt form preview").Should().BeTrue();
        f.ViewModel.CommandText = "prompt form preview";
        f.ViewModel.IsPromptFormControlInput.Should().BeTrue();
        if (voice) { await f.RaiseActivatedTranscriptAsync("Kora, prompt form preview", 1); }
        else { await f.RunAsync("prompt form preview"); }
        calls.Should().Be(1);
        f.ViewModel.Transcript.Should().Be("Complete exact preview.");
        if (voice) { f.TextToSpeech.SpokenText.Should().Be("Whole expanded request, without truncation."); }
        f.ViewModel.BindPromptFormCommands(null);
        f.ViewModel.IsPromptFormControlInput.Should().BeFalse();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("owner")]
    [InlineData("syntax")]
    [InlineData("activation")]
    [InlineData("call")]
    [InlineData("voice-owner")]
    public async Task PromptFormRefusalsNeverDispatchToTheFormOrOtherCommands(string boundary)
    {
        var f = await ReplyHostAsync();
        var calls = 0;
        if (boundary is not "unbound")
        {
            f.ViewModel.BindPromptFormCommands(new(() => boundary is not "owner", (_, _, _, _) =>
            { calls++; return Task.FromResult("Unexpected"); }));
        }
        f.ViewModel.CommandText = "unrelated text";
        f.ViewModel.IsPromptFormControlInput.Should().BeFalse();
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "voice-owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        await f.RaiseActivatedTranscriptAsync(boundary switch
        {
            "syntax" => "Kora, prompt form preview extra",
            "activation" => "prompt form preview",
            _ => "Kora, prompt form preview",
        }, 1);
        calls.Should().Be(0);
        f.Session.LockCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("output")]
    [InlineData("binding")]
    [InlineData("call")]
    public async Task PromptFormReadbackCannotCompleteAfterOutputOrAuthorityChanges(string boundary)
    {
        var f = await ReplyHostAsync();
        var completed = false;
        f.ViewModel.BindPromptFormCommands(new(() => true, async (_, _, current, speak) =>
        {
            await speak("The complete private expanded request.", current, CancellationToken.None);
            completed = true;
            return "Unexpected";
        }));
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "binding") { f.ViewModel.BindPromptFormCommands(null); }
            if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, prompt form review", 1);
        completed.Should().BeFalse();
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("io")]
    [InlineData("access")]
    [InlineData("cancelled")]
    [InlineData("argument")]
    public async Task PromptFormFailuresStayExplicitAndNeverFallThrough(string failure)
    {
        var f = new Fixture();
        f.ViewModel.BindPromptFormCommands(new(() => true, (_, _, _, _) => throw (failure switch
        {
            "invalid" => new InvalidOperationException("Synthetic"),
            "io" => new IOException("Synthetic"),
            "access" => new UnauthorizedAccessException("Synthetic"),
            "cancelled" => new OperationCanceledException("Synthetic"),
            _ => new ArgumentException("Synthetic"),
        })));
        await f.RunAsync("prompt form review");
        f.ViewModel.Transcript.Should().Contain("refused");
        f.Session.LockCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void PromptFormGrammarDoesNotShadowAnyExistingFixedPhraseSet()
    {
        var others = typeof(PromptFormVoiceCommand).Assembly.GetTypes().Concat(typeof(MainViewModel).Assembly.GetTypes())
            .Where(type => type != typeof(PromptFormVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        others.Should().Contain("answer question").And.Contain("approve once").And.Contain("read exact result");
        foreach (var phrase in others)
        {
            PromptFormVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var prompt in PromptFormVoiceCommand.FixedPhrases)
            {
                prompt.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(prompt, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
    }
}
