using AwesomeAssertions;

using Kora.Core.Communication;
using Kora.Core.Artifacts;
using Kora.Core.Dependencies;
using Kora.Core.Commands;
using Kora.Core.Customizations;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Theory]
    [InlineData("instructions editor", "List", null)]
    [InlineData("instructions list", "List", null)]
    [InlineData("instructions create example", "Create", "example")]
    [InlineData("Kora, instructions edit example", "Select", "example")]
    [InlineData("instructions inspect example", "Select", "example")]
    [InlineData("instructions save", "Save", null)]
    [InlineData("instructions validate", "Check for problems", null)]
    [InlineData("Kora, instructions validate", "Check for problems", null)]
    [InlineData("instructions compare", "Compare with saved", null)]
    [InlineData("Kora, instructions compare", "Compare with saved", null)]
    [InlineData("instructions rebase", "Update from saved file", null)]
    [InlineData("Kora, instructions rebase", "Update from saved file", null)]
    [InlineData("instructions restore", "Restore previous version", null)]
    [InlineData("Kora, instructions restore", "Restore previous version", null)]
    [InlineData("instructions refine", "Refine", null)]
    [InlineData("Kora, instructions refine", "Refine", null)]
    [InlineData("instructions copy new-copy", "Save as copy", "new-copy")]
    [InlineData("instructions rename new-id", "Rename", "new-id")]
    [InlineData("Kora, instructions rename new-id", "Rename", "new-id")]
    [InlineData("instructions recover-rename", "Finish rename", null)]
    [InlineData("Kora, instructions recover-rename", "Finish rename", null)]
    [InlineData("Kora, instructions copy new-copy", "Save as copy", "new-copy")]
    [InlineData("instructions reload", "Reload", null)]
    [InlineData("instructions discard", "Reload", null)]
    [InlineData("instructions cancel", "Cancel", null)]
    [InlineData("instructions delete", "Delete", null)]
    [InlineData("prompts editor", "List", null)]
    [InlineData("prompts list", "List", null)]
    [InlineData("prompts create example", "Create", "example")]
    [InlineData("Kora, prompts edit example", "Select", "example")]
    [InlineData("prompts inspect example", "Select", "example")]
    [InlineData("prompts save", "Save", null)]
    [InlineData("prompts validate", "Check for problems", null)]
    [InlineData("Kora, prompts validate", "Check for problems", null)]
    [InlineData("prompts compare", "Compare with saved", null)]
    [InlineData("Kora, prompts compare", "Compare with saved", null)]
    [InlineData("prompts rebase", "Update from saved file", null)]
    [InlineData("Kora, prompts rebase", "Update from saved file", null)]
    [InlineData("prompts copy new-copy", "Save as copy", "new-copy")]
    [InlineData("Kora, prompts copy new-copy", "Save as copy", "new-copy")]
    [InlineData("prompts reload", "Reload", null)]
    [InlineData("prompts discard", "Reload", null)]
    [InlineData("prompts cancel", "Cancel", null)]
    [InlineData("prompts delete", "Delete", null)]
    public async Task InstructionCommandsOpenCustomizationsOnTheRightTypeWithoutInferenceOrContentHistory(string text, string expected, string? name)
    {
        var f = await Fixture.CreateInitializedAsync();
        string? actual = null;
        string? target = null;
        CustomizationKind? kind = null;
        f.ViewModel.CustomizationRequested += command =>
        {
            actual = command.Operation; target = command.Name; kind = command.Kind;
            command.IsCurrent().Should().BeTrue();
            return Task.CompletedTask;
        };
        await f.RunAsync(text);
        kind.Should().Be(text.Contains("prompts", StringComparison.Ordinal) ? CustomizationKind.Prompt : CustomizationKind.Instruction);
        var observationCurrent = f.ViewModel.CaptureDefinitionObservationEligibility();
        observationCurrent().Should().BeTrue();
        await f.RunAsync(text);
        observationCurrent().Should().BeFalse();
        actual.Should().Be(expected);
        target.Should().Be(name);

        f.ViewModel.Transcript.Should().NotContain("example");
    }

    [Fact]
    public async Task MissingCustomizationsAndInvalidTargetSyntaxRemainLocal()
    {
        var f = await Fixture.CreateInitializedAsync();
        await f.RunAsync("instructions save");
        f.ViewModel.ResponseBody.Should().Contain("isn't available");
        await f.RunAsync("instructions create");
        await f.RunAsync("instructions create example extra body");
        await f.RunAsync("instructions save example");
        await f.RunAsync("instructions validate example");
        await f.RunAsync("instructions compare example");
        await f.RunAsync("instructions rebase example");
        await f.RunAsync("instructions refine example");
        await f.RunAsync("instructions rename");
        await f.RunAsync("instructions rename new-id extra");
        await f.RunAsync("instructions recover-rename extra");
        await f.RunAsync("prompts refine");
        await f.RunAsync("prompts rename new-id");
        await f.RunAsync("prompts recover-rename");
        await f.RunAsync("instructions unknown");
        await f.RunAsync("instructions disable example");
        await f.RunAsync("instructions stop-use extra");
        await f.RunAsync("prompts save");
        await f.RunAsync("prompts create");
        await f.RunAsync("prompts create example extra body");
        await f.RunAsync("prompts save example");
        await f.RunAsync("prompts validate body");
        await f.RunAsync("prompts compare example");
        await f.RunAsync("prompts rebase example");
        await f.RunAsync("prompts restore");
        await f.RunAsync("instructions restore example");
        await f.RunAsync("prompts unknown");
        await f.RunAsync("prompts disable example");
        await f.RunAsync("prompts stop-use extra");

        var calls = 0;
        f.ViewModel.CustomizationRequested += _ => { calls++; return Task.CompletedTask; };
        foreach (var invalid in new[] { "instructions create", "instructions save example", "instructions rename", "prompts refine",
            "prompts restore", "instructions activate", "prompts disable", "instructions stop-use" })
        { await f.RunAsync(invalid); }
        calls.Should().Be(0, "malformed and removed commands never reach Customizations");
        f.ViewModel.BindOwnedInstructionFreshness(null);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RefinementCapturesOriginalEligibilityAndRetiresItOnCallChange(bool routed, bool restore)
    {
        var f = await Fixture.CreateInitializedAsync();
        Func<bool>? captured = null;
        if (routed)
        {
            f.ViewModel.CustomizationRequested += command => { captured = command.IsCurrent; return Task.CompletedTask; };
            await f.RunAsync(restore ? "instructions restore" : "instructions refine");
        }
        else { captured = restore ? f.ViewModel.CaptureInstructionRestoreEligibility() : f.ViewModel.CaptureInstructionRefinementEligibility(); }
        captured!().Should().BeTrue();
        f.CallState.SetState(CallState.Active);
        captured().Should().BeFalse();

    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RefinementVoiceEntryRequiresCurrentNameAndPreservesOriginalChannel(bool prefixed, bool restore)
    {
        var f = await Fixture.CreateInitializedAsync();
        var calls = 0;
        f.ViewModel.CustomizationRequested += command =>
        {
            command.Operation.Should().Be(restore ? "Restore previous version" : "Refine");
            Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
            command.IsCurrent().Should().BeTrue();
            var eligible = restore ? f.ViewModel.CaptureInstructionRestoreEligibility() : f.ViewModel.CaptureInstructionRefinementEligibility();
            eligible().Should().BeTrue("Customizations captures the original voice channel while handling the command");
            calls++;
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync((prefixed ? "Kora, " : "") + (restore ? "instructions restore" : "instructions refine"), 1);
        calls.Should().Be(prefixed ? 1 : 0);

    }

    [Theory]
    [InlineData("rename renamed", "Rename", false)]
    [InlineData("rename renamed", "Rename", true)]
    [InlineData("recover-rename", "Finish rename", false)]
    [InlineData("recover-rename", "Finish rename", true)]
    public async Task RenameVoiceEntryRequiresCurrentNameAndKeepsOriginalChannel(string input, string expected, bool prefixed)
    {
        var f = await Fixture.CreateInitializedAsync();
        var calls = 0;
        f.ViewModel.CustomizationRequested += command =>
        {
            command.Operation.Should().Be(expected);
            Kora.Core.Diagnostics.HostActivity.RequireCurrent().Request.Origin.Should().Be(Kora.Core.Hosting.RequestOrigin.ActivatedVoice);
            command.IsCurrent().Should().BeTrue();
            calls++;
            return Task.CompletedTask;
        };
        await f.RaiseActivatedTranscriptAsync((prefixed ? "Kora, " : "") + "instructions " + input, 1);
        calls.Should().Be(prefixed ? 1 : 0);

    }

    [Fact]
    public async Task InstructionEditorEligibilityExpiresOnCallOrPrivacyChange()
    {
        var f = await Fixture.CreateInitializedAsync();
        var eligible = f.ViewModel.CaptureInstructionEditorEligibility();
        eligible().Should().BeTrue();
        f.CallState.SetState(CallState.Active);
        eligible().Should().BeFalse();
        f.CallState.SetState(CallState.Clear);
        eligible().Should().BeFalse();
        f.Session.IsUnlocked = false;
        f.ViewModel.CaptureInstructionEditorEligibility()().Should().BeFalse();
    }

    [Fact]
    public async Task UnknownAssistantPrefixDoesNotAdmitPrefixedInstructionCommands()
    {
        var f = new Fixture();
        f.NamePreferences.Name = "Supported Commands";
        await f.ViewModel.InitializeAsync();
        var calls = 0;
        f.ViewModel.CustomizationRequested += _ => { calls++; return Task.CompletedTask; };
        await f.RunAsync("Kora, instructions editor");
        calls.Should().Be(0);
        await f.RunAsync("instructions editor");
        calls.Should().Be(1);

    }
}