using AwesomeAssertions;
using Kora.Core.Providers;

namespace Kora.Core.UnitTests.Providers;

public sealed class PinnedModelsTests
{
    [Fact]
    public void PinsKeepPerServiceOrderAndRoundTripCanonically()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("sonnet")).Pin(ProviderService.Local, new("qwen"))
            .Pin(ProviderService.Claude, new("opus"));

        pins.For(ProviderService.Claude).Should().Equal(new ProviderChoiceId("sonnet"), new ProviderChoiceId("opus"));
        pins.For(ProviderService.Copilot).Should().BeEmpty();
        pins.Contains(ProviderService.Local, new("qwen")).Should().BeTrue();
        pins.Contains(ProviderService.Claude, new("qwen")).Should().BeFalse();
        var text = pins.Serialize();
        text.Should().Be("""{"Schema":1,"Services":[{"Service":1,"Models":["qwen"]},{"Service":3,"Models":["sonnet","opus"]}]}""");
        PinnedModels.Parse(text).Serialize().Should().Be(text);
    }

    [Fact]
    public void UnpinRemovesOnlyThatModelAndDropsEmptyServices()
    {
        var pins = PinnedModels.Empty.Pin(ProviderService.Claude, new("sonnet")).Pin(ProviderService.Claude, new("opus"));

        pins.Unpin(ProviderService.Claude, new("sonnet")).For(ProviderService.Claude).Should().Equal(new ProviderChoiceId("opus"));
        pins.Unpin(ProviderService.Claude, new("sonnet")).Unpin(ProviderService.Claude, new("opus")).Serialize()
            .Should().Be(PinnedModels.Empty.Serialize());
        pins.Unpin(ProviderService.Copilot, new("sonnet")).Serialize().Should().Be(pins.Serialize());
    }

    [Fact]
    public void PinRefusesDuplicatesFullListsAndUnknownServices()
    {
        var full = Enumerable.Range(0, PinnedModels.MaximumPerService)
            .Aggregate(PinnedModels.Empty, (pins, index) => pins.Pin(ProviderService.Copilot, new("model-" + index)));

        full.Invoking(pins => pins.Pin(ProviderService.Copilot, new("another"))).Should().Throw<InvalidOperationException>();
        full.Invoking(pins => pins.Pin(ProviderService.Copilot, new("model-0"))).Should().Throw<InvalidOperationException>();
        full.Invoking(pins => pins.Pin(ProviderService.Unset, new("model-0"))).Should().Throw<ArgumentOutOfRangeException>();
        full.Invoking(pins => pins.Pin((ProviderService)99, new("model-0"))).Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"Schema":2,"Services":[]}""")]
    [InlineData("""{"Schema":1,"Services":null}""")]
    [InlineData("""{"Schema":1,"Services":[null]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":null}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":[]}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":["a","a"]}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":[null]}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":["has space"]}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":0,"Models":["a"]}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":["a"]},{"Service":3,"Models":["b"]}]}""")]
    [InlineData("""{"Schema":1,"Services":[{"Service":3,"Models":["b"]},{"Service":1,"Models":["a"]}]}""")]
    [InlineData("""{"Schema":1, "Services":[]}""")]
    [InlineData("""{"Schema":1,"Services":[],"Extra":1}""")]
    [InlineData("""{"Services":[]}""")]
    [InlineData("""{"Schema":1,"Services":[""")]
    public void MalformedSavedDataIsRejectedWithoutDefaults(string text) =>
        FluentActions.Invoking(() => PinnedModels.Parse(text)).Should().Throw<InvalidDataException>();

    [Fact]
    public void OversizedOrOverfullSavedDataIsRejected()
    {
        FluentActions.Invoking(() => PinnedModels.Parse(new string(' ', PinnedModels.MaximumUtf8Bytes + 1))).Should().Throw<InvalidDataException>();
        var models = string.Join(',', Enumerable.Range(0, PinnedModels.MaximumPerService + 1).Select(index => "\"m" + index + "\""));
        FluentActions.Invoking(() => PinnedModels.Parse("{\"Schema\":1,\"Services\":[{\"Service\":3,\"Models\":[" + models + "]}]}"))
            .Should().Throw<InvalidDataException>();
    }
}
