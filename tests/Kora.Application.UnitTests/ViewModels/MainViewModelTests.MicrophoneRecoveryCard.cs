using AwesomeAssertions;
using Kora.Application.Voice;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Voice;
using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task Missing_exact_selection_is_not_filled_from_a_default_or_prior_answer()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DisableListeningFromTrayAsync();
        await f.ViewModel.EnableListeningFromRecoveryAsync(f.ViewModel.MicrophoneTopologyRevision, null,
            TestContext.Current.CancellationToken);
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.ViewModel.SelectedMicrophone = null;
        await f.ViewModel.EnableListeningFromTrayAsync(f.ViewModel.MicrophoneTopologyRevision);
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Protected_call_revisions_invalidate_recovery_input_without_converting_voice_origin()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DisableListeningFromTrayAsync();
        var revision = f.ViewModel.MicrophoneTopologyRevision;
        await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision,
            TestContext.Current.CancellationToken);
        using var activity = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Recovery);
        await f.ViewModel.SelectMicrophoneAsync(f.ViewModel.Microphones[1], revision);
        await f.ViewModel.EnableListeningFromTrayAsync(f.ViewModel.MicrophoneTopologyRevision);
        f.AudioPreferences.MicrophoneId.Should().BeNull();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Host_rejects_call_revision_change_during_validation_even_with_current_endpoint(bool enable)
    {
        var completion = new TaskCompletionSource<MicrophoneCatalogSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var catalog = new BoundedMicrophoneCatalog(() => completion.Task, TimeProvider.System, NullLogger.Instance);
        var f = CreateVoicePrivacyFixture(microphoneCatalog: catalog);
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DisableListeningFromTrayAsync();
        var revision = f.ViewModel.MicrophoneTopologyRevision;
        var operation = enable ? f.ViewModel.EnableListeningFromTrayAsync(revision)
            : f.ViewModel.SelectMicrophoneAsync(f.ViewModel.Microphones[1], revision);
        await f.ViewModel.SetManualCallAsync(true, RequestOrigin.LocalUi, f.ViewModel.CallPolicyRevision,
            TestContext.Current.CancellationToken);
        completion.SetResult(TraySnapshot());
        await operation;
        f.AudioPreferences.MicrophoneId.Should().BeNull();
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Displayed_enable_endpoint_and_newly_enumerated_choices_are_exact_not_name_authority()
    {
        var f = CreateVoicePrivacyFixture();
        await f.ViewModel.InitializeAsync();
        await f.ViewModel.DisableListeningFromTrayAsync();
        var revision = f.ViewModel.MicrophoneTopologyRevision;
        await f.ViewModel.EnableListeningFromRecoveryAsync(revision, f.ViewModel.Microphones[1],
            TestContext.Current.CancellationToken);
        f.ViewModel.IsVoiceEnabled.Should().BeFalse();
        f.Voice.Microphones = [new("other", "Headset")];
        f.Voice.DefaultMicrophoneId = "other";
        await f.ViewModel.SelectMicrophoneAsync(f.ViewModel.Microphones[1], revision);
        f.AudioPreferences.MicrophoneId.Should().BeNull();
    }
}