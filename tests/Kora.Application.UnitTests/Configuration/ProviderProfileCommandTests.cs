using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Providers;

namespace Kora.Application.UnitTests.Configuration;

public sealed class ProviderProfileCommandTests
{
    [Theory]
    [InlineData(ProviderService.Local)]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    public void ExplicitModelBrowsingAndRefreshDoNotRequestAServiceWrite(ProviderService service)
    {
        var list = ProviderProfileCommand.Parse("Kora, list settings.providers.models for " + service, "Kora")!;
        list.Operation.Should().Be(AppearanceCommandOperation.Get);
        list.Service.Should().Be(service);
        list.Refresh.Should().BeFalse();
        var refresh = ProviderProfileCommand.Parse("refresh settings.providers.profile for " + service, "Kora")!;
        refresh.Service.Should().Be(service);
        refresh.Refresh.Should().BeTrue();
        ProviderProfileCommand.Parse("set settings.providers.default-service to Ollama", "Kora")!.Service.Should().Be(ProviderService.Local);
        ProviderProfileCommand.Parse("review settings.providers.suggestion", "Kora")!.ReviewSuggestion.Should().BeTrue();
        ProviderProfileCommand.Parse("cancel settings.providers.suggestion", "Kora")!.DiscardSuggestion.Should().BeTrue();
    }

    [Theory]
    [InlineData(ProviderProfileField.Model)]
    [InlineData(ProviderProfileField.Reasoning)]
    [InlineData(ProviderProfileField.Context)]
    public void ExactIndividualFieldInputBindsIdsWithoutInferredScope(ProviderProfileField field)
    {
        var option = "settings.providers." + field.ToString().ToLowerInvariant();
        var text = "set " + option + " to Exact/V2 for Account at 42";
        var command = ProviderProfileCommand.Parse("Mira, " + text, "Mira")!;
        command.Field.Should().Be(field);
        command.FieldValue.Should().Be(new ProviderChoiceId("Exact/V2"));
        command.Account.Should().Be("Account");
        command.CatalogueRevision.Should().Be(42);
        command.Model.Should().BeNull();
        ProviderProfileCommand.Parse("get " + option, "Mira")!.Field.Should().Be(field);
        ProviderProfileCommand.Parse("status " + option, "Mira")!.Field.Should().Be(field);
        ProviderProfileCommand.Parse("Kora, " + text, "Mira")!.Field.Should().Be(field);
        ProviderProfileCommand.Parse("Aria, " + text, "Mira")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
    }

    [Theory]
    [InlineData("confirm", false)]
    [InlineData("cancel", true)]
    public void ConfirmationAndCancellationAcceptOnlyCanonicalHostIds(string verb, bool cancel)
    {
        var id = Guid.Parse("aaaaaaaa-1111-2222-3333-444444444444");
        var command = ProviderProfileCommand.Parse($"{verb} settings.providers.profile {id:D}", "Kora")!;
        command.Confirmation.Should().Be(id);
        command.Cancel.Should().Be(cancel);
        foreach (var value in new[] { id.ToString("D").ToUpperInvariant(), id.ToString("N"), Guid.Empty.ToString("D"), "foreign", id + " extra" })
        { ProviderProfileCommand.Parse($"{verb} settings.providers.profile {value}", "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify); }
    }

    [Theory]
    [InlineData("reset settings.providers.model")]
    [InlineData("set settings.providers.model to model for account at 01")]
    [InlineData("set settings.providers.model to model FOR account at 1")]
    [InlineData("set settings.providers.model to model for account AT 1")]
    [InlineData("set settings.providers.reasoning to é for account at 1")]
    [InlineData("set settings.providers.context to exact for é at 1")]
    [InlineData("set settings.providers.context to exact for account at -1")]
    [InlineData("set settings.providers.context to exact for account at 9223372036854775808")]
    [InlineData("set settings.providers.context to exact for account at 1 and summarize")]
    public void PartialUnknownAndMultiActionFieldSyntaxNeverWrites(string text)
    {
        ProviderProfileCommand.Parse(text, "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
    }

    [Theory]
    [InlineData("list app provider settings", AppearanceCommandOperation.List)]
    [InlineData("get settings.providers.profile", AppearanceCommandOperation.Get)]
    [InlineData("status settings.providers.profile", AppearanceCommandOperation.Get)]
    [InlineData("get settings.providers.default-service", AppearanceCommandOperation.Get)]
    [InlineData("list settings.providers.models", AppearanceCommandOperation.Get)]
    [InlineData("refresh settings.providers.profile", AppearanceCommandOperation.Get)]
    [InlineData("reset settings.providers.default-service", AppearanceCommandOperation.Reset)]
    [InlineData("reset settings.providers.profile", AppearanceCommandOperation.Reset)]
    [InlineData("sign in settings.providers.default-service", AppearanceCommandOperation.Get)]
    public void ExplicitAppDiscoveryAndResetParseWithoutInferredSessionScope(string input, AppearanceCommandOperation operation)
    {
        var command = ProviderProfileCommand.Parse(input, "Kora")!;
        command.Operation.Should().Be(operation);
        ProviderProfileCommand.Parse("Kora, " + input, "Kora")!.Operation.Should().Be(operation);
        ProviderProfileCommand.Parse("Kora " + input, "Kora")!.Operation.Should().Be(operation);
        command.TupleOnly.Should().Be(input.StartsWith("reset settings.providers.profile", StringComparison.Ordinal));
        command.SignIn.Should().Be(input.StartsWith("sign in", StringComparison.Ordinal));
        command.Refresh.Should().Be(input.StartsWith("refresh", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ProviderService.Unset)]
    [InlineData(ProviderService.Local)]
    [InlineData(ProviderService.Copilot)]
    [InlineData(ProviderService.Claude)]
    public void ExplicitServiceChoicesAreTypedAndDoNotSelectModels(ProviderService service)
    {
        var command = ProviderProfileCommand.Parse("set settings.providers.default-service to " + service, "Kora")!;
        command.Service.Should().Be(service);
        command.Model.Should().BeNull();
        command.Operation.Should().Be(AppearanceCommandOperation.Set);
    }

    [Fact]
    public void CompleteTuplePreservesExactIdsAndAccountCatalogueBinding()
    {
        var command = ProviderProfileCommand.Parse("set settings.providers.profile to Model/V2 effort-id window-id for account-id at 42", "Kora")!;
        command.Model.Should().Be("Model/V2");
        command.Reasoning.Should().Be("effort-id");
        command.Context.Should().Be("window-id");
        command.Account.Should().Be("account-id");
        command.CatalogueRevision.Should().Be(42);
    }

    [Theory]
    [InlineData("Use Claude")]
    [InlineData("for this request only use Codex")]
    [InlineData("for this session use Copilot")]
    [InlineData("set settings.providers.default-mode to LocalOnly")]
    [InlineData("hello")]
    [InlineData("Kora")]
    [InlineData("Korax get settings.providers.default-mode")]
    public void UnscopedOrOtherDomainInputNeverBecomesAnAppSetting(string input)
    {
        ProviderProfileCommand.Parse(input, "Kora").Should().BeNull();
    }

    [Theory]
    [InlineData("set settings.providers.default-service to 1")]
    [InlineData("set settings.providers.default-service to Other")]
    [InlineData("set settings.providers.default-service to Codex")]
    [InlineData("refresh settings.providers.profile for Codex")]
    [InlineData("list settings.providers.models for Codex")]
    [InlineData("set settings.providers.profile to model effort window")]
    [InlineData("set settings.providers.profile to model effort window FOR account at 1")]
    [InlineData("set settings.providers.profile to model effort window for account AT 1")]
    [InlineData("set settings.providers.profile to model effort window for account at nope")]
    [InlineData("set settings.providers.profile to model effort window for account at 0")]
    [InlineData("set settings.providers.profile to model effort window for account at 01")]
    [InlineData("set settings.providers.profile to é effort window for account at 1")]
    [InlineData("get settings.providers.other")]
    [InlineData("get settings.providers.profile\n")]
    public void UnknownNoncanonicalOrIncompleteInputRequiresExplicitClarification(string input)
    {
        ProviderProfileCommand.Parse(input, "Kora")!.Operation.Should().Be(AppearanceCommandOperation.Clarify);
    }

    [Fact]
    public void CompleteInputBoundIncludesActivationPrefixAndIds()
    {
        var command = ProviderProfileCommand.Parse("get settings.providers.profile " + new string('x', 1024), "Kora")!;
        command.Error.Should().Contain("1024");
        ProviderProfileCommand.FixedPhrases.Should().Contain("set settings.providers.default-service to Claude");
    }
}
