using AwesomeAssertions;

using Kora.Core.Hosting;

namespace Kora.Core.UnitTests.Hosting;

public sealed class SessionNameTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" name")]
    [InlineData("name ")]
    [InlineData("a\nb")]
    [InlineData("a\u200Db")]
    [InlineData("a\u2028b")]
    [InlineData("a\u2029b")]
    [InlineData("e\u0301")]
    public void Invalid_names_are_rejected_without_trimming_or_normalizing(string value)
    {
        var create = () => new SessionName(value);
        create.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Scalar_byte_and_utf16_boundaries_are_authoritative()
    {
        var ascii = new SessionName(new('a', SessionName.MaximumScalars));
        ascii.GetScalarCount().Should().Be(SessionName.MaximumScalars);
        ascii.Value.Should().HaveLength(120);
        var supplementary = string.Concat(Enumerable.Repeat("\U0001F600", 120));
        var name = new SessionName(supplementary);
        name.Value.Should().Be(supplementary);
        name.GetScalarCount().Should().Be(SessionName.MaximumScalars);
        new SessionName("é 日本語").Value.Should().Be("é 日本語");
        var scalars = () => new SessionName(new('a', 121));
        scalars.Should().Throw<InvalidDataException>();
        var bytes = () => new SessionName(supplementary + "\U0001F600");
        bytes.Should().Throw<InvalidDataException>();
        var surrogate = () => new SessionName("a" + (char)0xD800);
        surrogate.Should().Throw<InvalidDataException>();
        var lowSurrogate = () => new SessionName("a" + (char)0xDC00);
        lowSurrogate.Should().Throw<InvalidDataException>();
        var missing = () => new SessionName(null!);
        missing.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("a", 1)]
    [InlineData("é", 1)]
    [InlineData("\U0001F600", 1)]
    [InlineData("日本語", 3)]
    [InlineData("q\u0301", 2)]
    [InlineData("\U00010400é", 2)]
    public void AdmittedScalarCountIsNeitherUtf16BytesNorGraphemeCount(string text, int count) =>
        new SessionName(text).GetScalarCount().Should().Be(count);

    [Theory]
    [InlineData("  What's the weather\r\nin Sydney  ", "What's the weather")]
    [InlineData("\n\r\u2028\u2029 Plan\ttrip  to\u200B Paris\nsecond line", "Plan trip to Paris")]
    [InlineData("first\u2028second", "first")]
    [InlineData("first\u2029second", "first")]
    [InlineData("a\u0000b", "a b")]
    [InlineData("e\u0301 caf\u0065\u0301", "é café")]
    public void DerivedNamesUseTheFirstNonblankLineWithCollapsedSeparatorsAndNfc(string text, string expected) =>
        SessionName.Derive(text)!.Value.Should().Be(expected);

    [Fact]
    public void DerivedNamesTreatInvalidUtf16AsASeparatorRatherThanContent() =>
        SessionName.Derive("a" + (char)0xD800 + "b" + (char)0xDC00)!.Value.Should().Be("a b");

    [Fact]
    public void DerivedNamesAreBoundedOnScalarsWithAVisibleTruncationMarker()
    {
        var exact = new string('a', SessionName.MaximumDerivedScalars);
        SessionName.Derive(exact)!.Value.Should().Be(exact);
        SessionName.Derive(exact + "a")!.Value.Should().Be(new string('a', SessionName.MaximumDerivedScalars - 1) + "\u2026");
        var emoji = SessionName.Derive(string.Concat(Enumerable.Repeat("\U0001F600", 70)))!;
        emoji.GetScalarCount().Should().Be(SessionName.MaximumDerivedScalars);
        emoji.Value.Should().EndWith("\U0001F600\u2026");
        var words = SessionName.Derive(new string('a', SessionName.MaximumDerivedScalars - 2) + " bcd efg")!.Value;
        words.Should().Be(new string('a', SessionName.MaximumDerivedScalars - 2) + "\u2026");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \t ")]
    [InlineData("\u200B\r\n\u0000\uFFFD")]
    public void DerivationWithoutPresentableTextReturnsNoName(string text) =>
        SessionName.Derive(text).Should().BeNull();

    [Fact]
    public void DerivationRequiresText()
    {
        var derive = () => SessionName.Derive(null!);
        derive.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(SessionName.Default, true)]
    [InlineData(SessionName.NewConversationPlaceholder, true)]
    [InlineData("New chat", true)]
    [InlineData("new session", false)]
    [InlineData("Quick questions", false)]
    public void OnlyUnnamedAndFreshSessionPlaceholdersAreReplaceable(string? name, bool placeholder) =>
        SessionName.IsPlaceholder(name is null ? null : new SessionName(name)).Should().Be(placeholder);
}
