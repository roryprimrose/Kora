using System.Reflection;

using AwesomeAssertions;

using Kora.Application.Interaction;
using Kora.Application.UnitTests.Interaction;
using Kora.Application.ViewModels;
using Kora.Core.Commands;
using Kora.Core.Communication;
using Kora.Core.Hosting;
using Kora.Core.Voice;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("quiet routine notices for this run")]
    [InlineData("turn routine quiet off")]
    [InlineData("enable completion voice notices for this run")]
    [InlineData("turn off completion voice notices")]
    [InlineData("dismiss selected event")]
    [InlineData("defer selected event")]
    public async Task NoticeChoicesRequireCompletedReadbackAndSameChannelConfirmation(string command)
    {
        var f = await ReplyHostAsync();
        using var clock = new LocalEventBrokerTests.Fixture();
        var applied = 0;
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact. Exact run-only effect.",
            () => true, (origin, current) =>
            {
                current().Should().BeTrue();
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                f.TextToSpeech.SpokenText.Should().Contain("Selected session: Exact. Exact run-only effect.");
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                applied++;
                return Task.FromResult("Exact choice applied.");
            }), clock.Time);
        await f.RaiseActivatedTranscriptAsync("Kora, " + command, 1);
        applied.Should().Be(0);
        f.ViewModel.Transcript.Should().Contain("confirm notice choice");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm notice choice", 2);
        applied.Should().Be(1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm notice choice", 3);
        applied.Should().Be(1);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("read exact result")]
    [InlineData("review selected event")]
    [InlineData("dismiss selected event")]
    [InlineData("defer selected event")]
    [InlineData("quiet routine notices for this run")]
    public async Task TypedNoticeCommandsUseTheSameCapturedTargetWithoutSpeech(string command)
    {
        var f = new Fixture();
        var applied = 0;
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact.", () => true,
            (origin, current) =>
            {
                origin.Should().Be(RequestOrigin.LocalUi);
                current().Should().BeTrue();
                applied++;
                return Task.FromResult("Display or change complete.");
            }), TimeProvider.System);
        f.ViewModel.IsChatCommand("Kora, " + command).Should().BeTrue();
        await f.RunAsync(command);
        applied.Should().Be(command is "read exact result" or "review selected event" ? 1 : 0);
        if (applied == 0) { await f.RunAsync("confirm notice choice"); }
        applied.Should().Be(1);
        f.TextToSpeech.SpokenText.Should().BeNullOrEmpty();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("review selected event")]
    [InlineData("dismiss selected event")]
    [InlineData("defer selected event")]
    public async Task SelectedEventVoiceCommandsRequirePrivateCompletedReadback(string command)
    {
        var f = await ReplyHostAsync();
        var applied = 0;
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact. Content-free selected notice.",
            () => true, (origin, current) =>
            {
                origin.Should().Be(RequestOrigin.ActivatedVoice);
                current().Should().BeTrue();
                f.TextToSpeech.IsSpeaking.Should().BeFalse();
                applied++;
                return Task.FromResult("Selected notice reviewed.");
            }), TimeProvider.System);
        f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly;
        await f.RaiseActivatedTranscriptAsync("Kora, " + command, 1);
        await f.RaiseActivatedTranscriptAsync("Kora, confirm notice choice", 2);
        applied.Should().Be(0);
        f.ViewModel.DefaultResponseMode = ResponseOutputMode.Hybrid;
        await f.RaiseActivatedTranscriptAsync("Kora, " + command, 3);
        applied.Should().Be(command is "review selected event" ? 1 : 0);
        if (applied == 0) { await f.RaiseActivatedTranscriptAsync("Kora, confirm notice choice", 4); }
        applied.Should().Be(1);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("unbound")]
    [InlineData("none")]
    [InlineData("stale")]
    [InlineData("syntax")]
    [InlineData("capture-error")]
    public async Task InvalidNoticeTargetsNeverExecuteOrFallThrough(string boundary)
    {
        var f = new Fixture();
        var applied = false;
        if (boundary is not "unbound")
        {
            f.ViewModel.BindNoticeVoiceCommands(_ =>
            {
                if (boundary is "capture-error") { throw new IOException("Synthetic unavailable source"); }
                return boundary is "none" ? null : new("Exact session.", () => boundary is not "stale",
                    (_, _) => { applied = true; return Task.FromResult("Unexpected"); });
            }, TimeProvider.System);
        }
        await f.RunAsync(boundary is "syntax" ? "read exact result extra" : "read exact result");
        applied.Should().BeFalse();
        f.ViewModel.Transcript.Should().Contain("refused");
        f.Session.LockCalls.Should().Be(0);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("activation")]
    [InlineData("output")]
    [InlineData("call")]
    [InlineData("owner")]
    [InlineData("target")]
    [InlineData("binding")]
    public async Task NoticeReadbackRefusesUnavailableOrChangedVoiceAdmission(string boundary)
    {
        var f = await ReplyHostAsync();
        var current = true;
        var applied = false;
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact. Display only.", () => current,
            (_, _) => { applied = true; return Task.FromResult("Unexpected"); }), TimeProvider.System);
        if (boundary is "output") { f.ViewModel.DefaultResponseMode = ResponseOutputMode.VisualOnly; }
        if (boundary is "call") { f.CallState.SetState(CallState.Active); }
        if (boundary is "owner") { f.ViewModel.BindVoiceOwnershipGate(static () => false); }
        f.TextToSpeech.BeforeSpeak = () =>
        {
            if (boundary is "target") { current = false; }
            if (boundary is "binding") { f.ViewModel.BindNoticeVoiceCommands(null, TimeProvider.System); }
        };
        await f.RaiseActivatedTranscriptAsync(boundary is "activation" ? "read exact result" : "Kora, read exact result", 1);
        applied.Should().BeFalse();
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    public async Task NoticeReadbackCompletionCannotReviveRetiredTargetOrHostAdmission(string boundary)
    {
        var f = await ReplyHostAsync();
        var current = true;
        var applied = false;
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact. Display only.", () => current,
            (_, _) => { applied = true; return Task.FromResult("Unexpected"); }), TimeProvider.System);
        f.ViewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(MainViewModel.IsSpeaking) && !f.ViewModel.IsSpeaking)
            {
                if (boundary is "target") { current = false; }
                else { f.ViewModel.BindNoticeVoiceCommands(null, TimeProvider.System); }
            }
        };
        await f.RaiseActivatedTranscriptAsync("Kora, read exact result", 1);
        applied.Should().BeFalse();
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public async Task NoticeDisplayRefusesOverlappingCommandsUntilItsExactOperationCompletes()
    {
        var f = await ReplyHostAsync();
        var applied = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact. Display only.",
            () => true, async (_, _) =>
            {
                applied++;
                entered.SetResult();
                await release.Task;
                return "Exact result displayed.";
            }), TimeProvider.System);
        var reading = f.RaiseActivatedTranscriptAsync("Kora, read exact result", 1);
        try
        {
            (await Task.WhenAny(reading, entered.Task)).Should().BeSameAs(entered.Task);
            await f.RunAsync("read exact result");
            f.ViewModel.Transcript.Should().Contain("refused");
            applied.Should().Be(1);
        }
        finally { release.SetResult(); await reading; }
        f.ViewModel.Transcript.Should().Be("Exact result displayed.");
        await f.RunAsync("confirm notice choice");
        f.ViewModel.Transcript.Should().Contain("refused");
        applied.Should().Be(1);
        await f.ViewModel.DisposeAsync();
    }

    [Theory]
    [InlineData("target")]
    [InlineData("binding")]
    [InlineData("expired")]
    [InlineData("rollback")]
    [InlineData("channel")]
    [InlineData("cancel")]
    [InlineData("failure")]
    public async Task NoticeConfirmationRevalidatesItsExactChoiceAndNeverRetries(string boundary)
    {
        var f = await ReplyHostAsync();
        using var clock = new LocalEventBrokerTests.Fixture();
        var current = true;
        var calls = 0;
        f.ViewModel.BindNoticeVoiceCommands(_ => new("Selected session: Exact.", () => current,
            (_, _) =>
            {
                calls++;
                throw new IOException("Synthetic write unconfirmed");
            }), clock.Time);
        await f.RaiseActivatedTranscriptAsync("Kora, turn routine quiet off", 1);
        if (boundary is "target") { current = false; }
        if (boundary is "binding") { f.ViewModel.BindNoticeVoiceCommands(null, clock.Time); }
        if (boundary is "expired") { clock.Time.Now = clock.Time.Now.AddSeconds(60); }
        if (boundary is "rollback") { clock.Time.Now = clock.Time.Now.AddSeconds(-1); }
        if (boundary is "channel") { await f.RunAsync("confirm notice choice"); }
        else
        {
            if (boundary is "cancel") { await f.RaiseActivatedTranscriptAsync("Kora, cancel notice choice", 2); }
            await f.RaiseActivatedTranscriptAsync("Kora, confirm notice choice", 3);
        }
        calls.Should().Be(boundary is "failure" ? 1 : 0);
        f.ViewModel.Transcript.Should().Contain("refused");
        await f.RaiseActivatedTranscriptAsync("Kora, confirm notice choice", 4);
        calls.Should().Be(boundary is "failure" ? 1 : 0);
        await f.ViewModel.DisposeAsync();
    }

    [Fact]
    public void NoticeGrammarIsDisjointFromEveryExistingFixedPhraseSet()
    {
        var types = typeof(NoticeVoiceCommand).Assembly.GetTypes()
            .Concat(typeof(MainViewModel).Assembly.GetTypes());
        var others = types.Where(type => type != typeof(NoticeVoiceCommand))
            .Select(type => type.GetProperty("FixedPhrases", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(property => property is not null && typeof(IEnumerable<string>).IsAssignableFrom(property.PropertyType))
            .SelectMany(property => (IEnumerable<string>)property!.GetValue(null)!).ToArray();
        others.Should().Contain("answer question").And.Contain("approve once");
        foreach (var phrase in others)
        {
            NoticeVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var notice in NoticeVoiceCommand.FixedPhrases)
            {
                phrase.StartsWith(notice, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                notice.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
    }
}
