using AwesomeAssertions;
using Kora.Core.Customizations;
using Kora.Core.Dependencies;
using Kora.Definitions.Artifacts;
using Kora.Definitions.Instructions;

namespace Kora.Definitions.UnitTests.Instructions;

public sealed class EmbeddedInstructionCatalogueTests
{
    [Fact]
    public void BuiltInInstructionIsTheReviewedReadOnlyRuleNotAnInvocation()
    {
        var item = EmbeddedInstructionCatalogue.Load().Should().ContainSingle().Subject;
        item.Source.Kind.Should().Be(CustomizationKind.Instruction);
        item.Source.Scope.Should().Be(CustomizationScope.BuiltIn);
        item.Source.IsReadOnly.Should().BeTrue();
        item.Source.IsBuiltInInstruction.Should().BeTrue();
        var file = item.Files.Should().ContainSingle().Subject;
        file.Digest.Should().Be("105040bde7507c4dbea5ce75f239e7799c75cc3f18a2eee8cdd827524355194e");
        file.Text.Should().Contain("named parameters").And.Contain("Never ask anyone to paste secrets")
            .And.Contain("do not provide or run");
        SensitiveDataInstruction.ApplyTo("Original policy", included: true).Should().Be("Original policy\n\n" + file.Text);
        SensitiveDataInstruction.ApplyTo("Original policy", included: false).Should().Be("Original policy");
        using var catalogue = EmbeddedArtifactCatalogue.Load();
        catalogue.Artifacts.Should().NotContain(artifact => artifact.Id == item.Source.Id);
    }
}
