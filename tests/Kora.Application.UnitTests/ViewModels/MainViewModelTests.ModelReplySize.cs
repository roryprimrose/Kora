using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Application.UnitTests.Configuration;
using Kora.Core.Dependencies;

namespace Kora.Application.UnitTests.ViewModels;

public sealed partial class MainViewModelTests
{
    [Fact]
    public async Task EachServicesLongestReplySavesWhenChangedAndResetsToMedium()
    {
        var fixture = await Fixture.CreateInitializedAsync();
        var store = new ReplySizeStore();
        var preferences = new LocalModelReplySizePreferences(store);
        fixture.ViewModel.ModelReplySizeChoices.Should().Equal(
            "Small (4 KB)", "Medium (8 KB)", "Large (32 KB)", "Extra large (64 KB)");
        fixture.ViewModel.BindModelReplySizes(preferences);
        fixture.ViewModel.ClaudeReplySize.Should().Be((int)ModelReplySize.Medium);
        fixture.ViewModel.OnDeviceReplySize.Should().Be((int)ModelReplySize.Medium);

        fixture.ViewModel.ClaudeReplySize = (int)ModelReplySize.ExtraLarge;
        await fixture.ViewModel.PreferenceUpdate;
        fixture.ViewModel.OnDeviceReplySize = (int)ModelReplySize.Small;
        await fixture.ViewModel.PreferenceUpdate;

        preferences.Load(ModelProviderIdentity.Claude).Should().Be(ModelReplySize.ExtraLarge);
        preferences.Load(ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Small);
        fixture.ViewModel.ClaudeReplySize.Should().Be((int)ModelReplySize.ExtraLarge);
        fixture.ViewModel.OnDeviceReplySize.Should().Be((int)ModelReplySize.Small);
        fixture.ViewModel.ClaudeReplySize = (int)ModelReplySize.ExtraLarge;
        fixture.ViewModel.ClaudeReplySize = -1;
        FluentActions.Invoking(() => fixture.ViewModel.OnDeviceReplySize = 4).Should().Throw<ArgumentOutOfRangeException>();

        await fixture.ViewModel.ResetClaudeReplySizeCommand.ExecuteAsync();
        await fixture.ViewModel.PreferenceUpdate;
        await fixture.ViewModel.ResetOnDeviceReplySizeCommand.ExecuteAsync();
        await fixture.ViewModel.PreferenceUpdate;
        preferences.Load(ModelProviderIdentity.Claude).Should().Be(ModelReplySize.Medium);
        preferences.Load(ModelProviderIdentity.Ollama).Should().Be(ModelReplySize.Medium);
        fixture.Audit.Events.Count(item => string.Equals(item.ActionId, "configuration.model-reply-size", StringComparison.Ordinal)).Should().Be(8,
            "each change and reset has requested and terminal audit");

        FluentActions.Invoking(() => fixture.ViewModel.BindModelReplySizes(preferences)).Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => fixture.ViewModel.BindModelReplySizes(null!)).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task AFailedOrUnboundReplySizeWriteKeepsTheSavedChoiceAndAnUnreadableOneShowsNoChoice()
    {
        var unbound = await Fixture.CreateInitializedAsync();
        unbound.ViewModel.ClaudeReplySize = (int)ModelReplySize.Large;
        await unbound.ViewModel.PreferenceUpdate;
        unbound.ViewModel.ClaudeReplySize.Should().Be((int)ModelReplySize.Medium);

        var fixture = await Fixture.CreateInitializedAsync();
        var store = new ReplySizeStore();
        store.WriteText("model-reply-size-on-device.txt", "huge");
        store.FailWrite = true;
        fixture.ViewModel.BindModelReplySizes(new LocalModelReplySizePreferences(store));
        fixture.ViewModel.OnDeviceReplySize.Should().Be(-1, "an unreadable saved size is not shown as a choice");
        fixture.ViewModel.ClaudeReplySize.Should().Be((int)ModelReplySize.Medium);
        fixture.ViewModel.OnDeviceReplySize = (int)ModelReplySize.Large;
        await fixture.ViewModel.PreferenceUpdate;
        fixture.ViewModel.OnDeviceReplySize.Should().Be(-1);
    }
}
