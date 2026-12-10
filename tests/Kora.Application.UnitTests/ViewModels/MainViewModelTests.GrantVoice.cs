using AwesomeAssertions;
using Kora.Application.UnitTests.Interaction;
using Kora.Core.Commands;
using Kora.Core.Context;
using Kora.Core.Hosting;
using Kora.Application.Configuration;
using Kora.Application.Interaction;
using Kora.Application.Interaction.FileAccess;
using Kora.Application.UnitTests.Interaction.FileAccess;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FileRemovalAutomaticReplyAnswersTheExactNativeReviewChoice(bool batch, bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(FileAccessHarness.Folder(@"C:\Private"));
        await using var control = new FileAccessControlAdmission(grants.Intents, grants.Store, new(grants.Intents), files.Service);
        using var target = new ExactGrantsViewModel(grants.Store, grants.Control, grants.Access, () => grants.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(grants.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        await target.RefreshAsync(TestContext.Current.CancellationToken);
        target.SelectedPermission = target.PermissionRows.Single(row => row.Grant is FileAccessPermissionGrant);
        target.PreviewFileAccessRemoval(batch);
        model.BindGrantVoiceTarget(() => target);
        var prefix = "file access rule " + (batch ? "batch " : "") + "removal ";
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript = prefix + (cancel ? "cancel" : "confirm");
        await f.RaiseActivatedTranscriptAsync("Kora, " + prefix + "confirm", 1);
        files.Store.Rules[rule.Id].IsActive.Should().Be(cancel, model.Transcript);
        f.Voice.StartedPhrases.Should().Equal(prefix + "confirm", prefix + "cancel");
    }

    [Theory]
    [InlineData("no-target")]
    [InlineData("cancel-empty")]
    [InlineData("batch-mismatch")]
    [InlineData("selection")]
    [InlineData("authority")]
    [InlineData("different-target")]
    [InlineData("late-playback")]
    [InlineData("binding")]
    [InlineData("playback")]
    [InlineData("typed")]
    [InlineData("call")]
    public async Task FileRemovalVoiceRefusesRetiredIncompleteOrUnavailableReviews(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(FileAccessHarness.Folder(@"C:\Private"));
        await using var control = new FileAccessControlAdmission(grants.Intents, grants.Store, new(grants.Intents), files.Service);
        using var target = new ExactGrantsViewModel(grants.Store, grants.Control, grants.Access, () => grants.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(grants.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        await target.RefreshAsync(TestContext.Current.CancellationToken);
        target.SelectedPermission = target.PermissionRows.Single(row => row.Grant is FileAccessPermissionGrant);
        var otherTarget = false;
        model.BindGrantVoiceTarget(boundary is "no-target" ? null : () => otherTarget ? grants.State : target);
        if (boundary is "binding") { f.TextToSpeech.BeforeSpeak = () => model.BindGrantVoiceTarget(null); }
        if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("Synthetic playback failure"); }
        if (boundary is "late-playback")
        {
            model.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(model.IsSpeaking), StringComparison.Ordinal) && !model.IsSpeaking)
                { target.SetPermissionSelection([]); }
            };
        }
        if (boundary is "typed") { await f.RunAsync("file access rule removal review"); }
        else
        {
            await f.RaiseActivatedTranscriptAsync("Kora, file access rule removal "
                + (boundary is "cancel-empty" ? "cancel" : "review"), 1);
        }
        if (boundary is "selection") { target.SetPermissionSelection([]); }
        if (boundary is "authority") { grants.Access.ControlRevision++; }
        if (boundary is "different-target") { otherTarget = true; }
        if (boundary is "call")
        { await model.SetManualCallAsync(true, RequestOrigin.LocalUi, model.CallPolicyRevision, TestContext.Current.CancellationToken); }
        if (boundary is "batch-mismatch")
        { await f.RaiseActivatedTranscriptAsync("Kora, file access rule batch removal cancel", 1); }
        else if (boundary is "selection" or "authority" or "different-target" or "call")
        { await f.RaiseActivatedTranscriptAsync("Kora, file access rule removal confirm", 1); }
        files.Store.Rules[rule.Id].IsActive.Should().BeTrue(model.Transcript);
        files.Store.Audits.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task FileAccessRemovalVoiceReadsOnlyKindsEffectsAndCoverageThenAnswersExactly(bool batch, bool cancel)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        using var files = new FileAccessHarness();
        var rule = files.Seed(FileAccessHarness.Folder(@"C:\Private"));
        await using var control = new FileAccessControlAdmission(grants.Intents, grants.Store, new(grants.Intents), files.Service);
        using var target = new ExactGrantsViewModel(grants.Store, grants.Control, grants.Access, () => grants.Eligible,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ExactGrantsViewModel>.Instance,
            new(grants.Store, fileAccess: files.Store), managementView: true, fileAccess: new(control, files.Broker, files.Picker));
        await target.RefreshAsync(TestContext.Current.CancellationToken);
        target.SelectedPermission = target.PermissionRows.Single(row => row.Grant is FileAccessPermissionGrant);
        model.BindGrantVoiceTarget(() => target);
        var prefix = "Kora, file access rule " + (batch ? "batch " : "") + "removal ";
        await f.RaiseActivatedTranscriptAsync(prefix + "review", 1);
        f.TextToSpeech.SpokenText.Should().Contain("1 file-access rules").And.Contain("Read, Allow, Subtree")
            .And.NotContain(@"C:\Private").And.NotContain(files.Script.SkillId);
        files.Store.Audits.Should().BeEmpty();
        await f.RaiseActivatedTranscriptAsync(prefix + (cancel ? "cancel" : "confirm"), 1);
        files.Store.Rules[rule.Id].IsActive.Should().Be(cancel, model.Transcript);
        if (!cancel) { files.Store.Audits.Single().Request.Origin.Should().Be(RequestOrigin.ActivatedVoice); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GrantBatchVoiceAutomaticReplyAnswersNativePreviewThroughItsExactChoice(bool cancel)
    {
        var f = await AutomaticConfirmationHost();
        await using var model = f.ViewModel;
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await grants.State.RefreshAsync(TestContext.Current.CancellationToken);
        grants.State.SetBatchSelection([grants.Preview]);
        await grants.State.PreviewBatchAsync(TestContext.Current.CancellationToken);
        model.BindGrantVoiceTarget(() => grants.State);
        f.TextToSpeech.BeforeSpeak = () => f.Voice.EarlyTranscript =
            cancel ? "grant batch revocation cancel" : "grant batch revocation confirm";
        await f.RaiseActivatedTranscriptAsync("Kora, grant batch revocation confirm", 1);
        grants.Store.Revokes.Should().Be(cancel ? 0 : 1, model.Transcript);
        f.Voice.StartedPhrases.Should().Equal("grant batch revocation confirm", "grant batch revocation cancel");
    }

    [Theory]
    [InlineData("no-target")]
    [InlineData("cancel-empty")]
    [InlineData("late-preview")]
    [InlineData("late-playback")]
    public async Task GrantBatchVoiceWithholdsReviewAndMutationWhenTargetRetires(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var model = f.ViewModel;
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        await grants.State.RefreshAsync(TestContext.Current.CancellationToken);
        grants.State.SetBatchSelection([grants.Preview]);
        model.BindGrantVoiceTarget(boundary is "no-target" ? null : () => grants.State);
        if (boundary is "late-preview") { grants.Store.BeforePreview = () => grants.State.ScopeFilter = "Once"; }
        if (boundary is "late-playback")
        {
            model.PropertyChanged += (_, args) =>
            {
                if (string.Equals(args.PropertyName, nameof(model.IsSpeaking), StringComparison.Ordinal) && !model.IsSpeaking)
                { grants.State.SetBatchSelection([]); }
            };
        }
        await f.RaiseActivatedTranscriptAsync("Kora, grant batch revocation " + (boundary is "cancel-empty" ? "cancel" : "review"), 1);
        grants.Store.Revokes.Should().Be(0);
        grants.State.CanRevokeBatch.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GrantBatchVoiceReadsFrozenContentFreeSelectionThenConfirmsOrCancels(bool cancel)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.State.RefreshAsync(TestContext.Current.CancellationToken);
            grants.State.SetBatchSelection([grants.Preview]);
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            await f.RaiseActivatedTranscriptAsync("Kora, grant batch revocation review", 1);
            f.TextToSpeech.SpokenText.Should().Contain("1 permission grants").And.Contain("Perpetual: 1")
                .And.Contain("BoundedRead").And.NotContain(grants.Preview.Grant.Id.Value.ToString("D"));
            grants.Store.Revokes.Should().Be(0);
            await f.RaiseActivatedTranscriptAsync("Kora, grant batch revocation " + (cancel ? "cancel" : "confirm"), 1);
            grants.Store.Revokes.Should().Be(cancel ? 0 : 1, f.ViewModel.Transcript);
            if (!cancel) { grants.Store.RevokeRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice); }
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("selection")]
    [InlineData("call")]
    [InlineData("playback")]
    [InlineData("typed")]
    [InlineData("closed")]
    public async Task GrantBatchVoiceRefusesChangedSelectionOrUnavailablePrivateSpeech(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.State.RefreshAsync(TestContext.Current.CancellationToken);
            grants.State.SetBatchSelection([grants.Preview]);
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("Synthetic speech failure"); }
            if (boundary is "typed") { await f.RunAsync("grant batch revocation review"); }
            else { await f.RaiseActivatedTranscriptAsync("Kora, grant batch revocation review", 1); }
            if (boundary is "selection") { grants.State.SetBatchSelection([]); }
            if (boundary is "closed") { f.ViewModel.BindGrantVoiceTarget(() => null); }
            if (boundary is "call")
            { await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); }
            if (boundary is not "typed") { await f.RaiseActivatedTranscriptAsync("Kora, grant batch revocation confirm", 1); }
            grants.Store.Revokes.Should().Be(0);
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Fact]
    public async Task GrantHistoryVoiceReadsFirstAndNextPagesWithoutRevokeOrIdentifierSpeech()
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.InspectAsync();
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
            grants.Store.HistoryResult = new(grants.Preview, [], "cursor", DateTimeOffset.UnixEpoch,
                1, new string('a', 64), 1, 1, false);
            await f.RaiseActivatedTranscriptAsync("Kora, grant history read", 1);
            grants.Store.HistoryReads.Should().Be(1, f.ViewModel.Transcript);
            grants.Store.HistoryViewer!.Origin.Should().Be(RequestOrigin.ActivatedVoice);
            f.TextToSpeech.SpokenText.Should().Contain("0 entries").And.Contain("More history remains")
                .And.NotContain(grants.Preview.Grant.Id.Value.ToString("D"));
            grants.Store.HistoryResult = grants.Store.HistoryResult with { Next = null };
            await f.RaiseActivatedTranscriptAsync("Kora, grant history next", 1);
            grants.Store.HistoryReads.Should().Be(2, f.ViewModel.Transcript);
            grants.Store.HistoryCursor.Should().Be("cursor");
            f.TextToSpeech.SpokenText.Should().Contain("No more pages");
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation confirm", 1);
            grants.Store.Revokes.Should().Be(0);
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("no-inspection")]
    [InlineData("no-target")]
    [InlineData("closed")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("call")]
    [InlineData("playback")]
    [InlineData("binding")]
    [InlineData("storage")]
    public async Task GrantHistoryVoiceRefusesWithoutCurrentInspectedPrivateTargetAndPermittedSpeech(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            if (boundary is not "no-inspection") { await grants.InspectAsync(); }
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            if (boundary is "no-target") { f.ViewModel.BindGrantVoiceTarget(null); }
            if (boundary is "closed") { f.ViewModel.BindGrantVoiceTarget(() => null); }
            if (boundary is "call")
            { await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); }
            if (boundary is "playback") { f.TextToSpeech.SpeakException = new IOException("Synthetic playback failure"); }
            if (boundary is "binding") { f.TextToSpeech.BeforeSpeak = () => f.ViewModel.BindGrantVoiceTarget(null); }
            if (boundary is "storage") { grants.Store.ReadFailure = new IOException("Synthetic read failure"); }
            if (boundary is "typed") { await f.RunAsync("grant history read"); }
            else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "grant history read", 1); }
            grants.Store.HistoryReads.Should().Be(boundary is "storage" ? 1 : 0);
            grants.Store.Revokes.Should().Be(0);
            if (boundary is not "unprefixed") { f.ViewModel.Transcript.Should().Contain("could not be read"); }
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GrantVoiceReadsOneExactInspectedRecordThenSeparatelyConfirmsOrCancels(bool cancel)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.InspectAsync();
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation review", 1);
            f.TextToSpeech.SpokenText.Should().Contain(grants.Preview.Grant.Id.Value.ToString("D"))
                .And.Contain("bounded.read").And.Contain("Perpetual").And.Contain("no automatic expiry")
                .And.Contain("Original session");
            grants.Store.Revokes.Should().Be(0);
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation " + (cancel ? "cancel" : "confirm"), 1);
            grants.Store.Revokes.Should().Be(cancel ? 0 : 1, f.ViewModel.Transcript);
            if (!cancel) { grants.Store.RevokeRequest!.Origin.Should().Be(RequestOrigin.ActivatedVoice); }
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation confirm", 1);
            grants.Store.Revokes.Should().Be(cancel ? 0 : 1);
            f.ViewModel.Transcript.Should().Contain("refused");
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Theory]
    [InlineData("no-preview")]
    [InlineData("selection")]
    [InlineData("batch")]
    [InlineData("binding")]
    [InlineData("call")]
    [InlineData("typed")]
    [InlineData("unprefixed")]
    [InlineData("playback")]
    [InlineData("storage")]
    [InlineData("no-target")]
    [InlineData("closed-target")]
    [InlineData("after-playback")]
    public async Task GrantVoiceNeverRevokesWithoutCurrentCompletedSingleReadback(string boundary)
    {
        var f = await ReplyHostAsync();
        await using var grants = new ExactGrantsViewModelTests.Fixture();
        try
        {
            await grants.InspectAsync();
            f.ViewModel.BindGrantVoiceTarget(() => grants.State);
            if (boundary is "no-target") { f.ViewModel.BindGrantVoiceTarget(null); }
            if (boundary is "closed-target") { f.ViewModel.BindGrantVoiceTarget(() => null); }
            if (boundary is "after-playback")
            {
                f.ViewModel.PropertyChanged += (_, args) =>
                {
                    if (string.Equals(args.PropertyName, nameof(f.ViewModel.IsSpeaking), StringComparison.Ordinal) && !f.ViewModel.IsSpeaking)
                    { grants.State.Selected = null; }
                };
            }
            if (boundary is "no-preview") { grants.State.Selected = null; }
            if (boundary is "batch") { grants.State.SetBatchSelection([grants.Preview]); }
            if (boundary is "playback") { f.TextToSpeech.SpeakException = new InvalidOperationException("Synthetic playback failure"); }
            if (boundary is "typed") { await f.RunAsync("grant revocation review"); }
            else { await f.RaiseActivatedTranscriptAsync((boundary is "unprefixed" ? "" : "Kora, ") + "grant revocation review", 1); }
            if (boundary is "selection") { grants.State.Selected = null; }
            if (boundary is "binding") { f.ViewModel.BindGrantVoiceTarget(null); }
            if (boundary is "call")
            { await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision, TestContext.Current.CancellationToken); }
            if (boundary is "storage") { grants.Store.RevokeFailure = new IOException("Synthetic storage failure"); }
            await f.RaiseActivatedTranscriptAsync("Kora, grant revocation confirm", 1);
            grants.Store.Revokes.Should().Be(0);
        }
        finally { await f.ViewModel.DisposeAsync(); }
    }

    [Fact]
    public void NewVoiceFamiliesAreDisjointFromAllExistingFixedPhrasesAndModelPrefixesBothWays()
    {
        var fresh = GrantVoiceCommand.FixedPhrases.Concat(ClipboardQuestionVoiceCommand.FixedPhrases).ToArray();
        var types = typeof(GrantVoiceCommand).Assembly.GetTypes()
            .Concat(typeof(Kora.Application.ViewModels.MainViewModel).Assembly.GetTypes());
        foreach (var type in types.Where(type => type != typeof(GrantVoiceCommand) && type != typeof(ClipboardQuestionVoiceCommand)))
        {
            var property = type.GetProperty("FixedPhrases", System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (property?.GetValue(null) is not IEnumerable<string> phrases) { continue; }
            foreach (var phrase in phrases)
            {
                GrantVoiceCommand.Parse(phrase, "Kora").Should().BeNull(type.FullName + ": " + phrase);
                ClipboardQuestionVoiceCommand.Parse(phrase, "Kora").Should().BeNull(type.FullName + ": " + phrase);
                foreach (var added in fresh)
                {
                    added.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                    phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(type.FullName + ": " + phrase);
                }
            }
        }
        foreach (var phrase in fresh)
        {
            ModelSelectionCommand.Parse(phrase, "Kora").Should().BeNull();
            ModelChangeCommand.Parse(phrase, "Kora").Should().BeNull();
            SessionCommand.Parse(phrase, "Kora").Should().BeNull();
        }
        foreach (var phrase in SessionCommand.DiscoveryPhrases.Append("session source open 00000000-0000-0000-0000-000000000001"))
        {
            GrantVoiceCommand.Parse(phrase, "Kora").Should().BeNull(phrase);
            foreach (var added in GrantVoiceCommand.FixedPhrases)
            {
                added.StartsWith(phrase, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
                phrase.StartsWith(added, StringComparison.OrdinalIgnoreCase).Should().BeFalse(phrase);
            }
        }
    }
}
