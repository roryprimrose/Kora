using System.Diagnostics;
using AwesomeAssertions;
using Kora.Application.Configuration;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;

namespace Kora.Application.UnitTests.Configuration;

[Collection("Host tracing")]
public sealed class ProviderModelBindingConfigurationTests : IDisposable
{
    private readonly ActivityListener listener = new()
    {
        ShouldListenTo = source => source.Name.StartsWith("Kora.", StringComparison.Ordinal),
        Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
    };
    public ProviderModelBindingConfigurationTests() => ActivitySource.AddActivityListener(listener);
    public void Dispose() => listener.Dispose();

    private static ProviderProfileTuple Legacy(long revision = 1) =>
        new(ProviderService.Local, new("account"), new(revision), new("exact-model"), new("managed-effort"), new("managed-window"));

    private static ProviderProfileChoice LocalChoice(ProviderProfileConfigurationFixture f) =>
        f.Service.Choices.Single(choice => choice.Service == ProviderService.Local);

    private static ProviderProfileChoice ExactModelChoice(ProviderProfileConfigurationFixture f)
    {
        var model = f.Service.Models.Single(item => item.Id == new ProviderChoiceId("exact-model"));
        return f.Service.CreateTupleChoice(model, model.Reasoning[0], model.Context[0]);
    }

    [Fact]
    public async Task SavedAppChoiceSurvivesUnrelatedCatalogueChangesWhileTurnsCaptureTheCurrentSnapshot()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        (await f.Apply(f.TupleChoice())).Should().BeTrue();
        var saved = f.Preferences.Value!.For(ProviderService.Local)!;
        saved.ModelBinding.Should().Be(TestModelBindings.For("exact-model"));

        f.Catalogue.ExtraModels = ["unrelated-model"];
        f.Catalogue.Revision = 2;
        await f.Refresh();
        f.Service.Get().Effective.Should().Be(saved);
        f.Service.ExplainSaved(LocalChoice(f)).Should().Be(ProviderSelectionAvailability.Available);
        var turn = await f.Service.ResolveTurnAsync(static () => true, SessionProviderOverrides.Inherit, f.Token);
        turn.Tuple.Should().Be(new ProviderProfileTuple(ProviderService.Local, new("account"), new(2), saved.Model, saved.Reasoning, saved.Context));
        turn.Selection.Should().NotBeNull();
        turn.Current().Should().BeTrue();
        (await f.Service.ValidateTurnAsync(turn.Tuple!, f.Token)).Should().BeTrue();

        // A captured turn keeps exact snapshot semantics even though the saved choice still resolves.
        f.Catalogue.ExtraModels = [];
        f.Catalogue.Revision = 3;
        (await f.Service.ValidateTurnAsync(turn.Tuple!, f.Token)).Should().BeFalse();
        await f.Refresh();
        f.Service.Get().Effective.Should().Be(saved);

        f.Catalogue.BindingVariant = "changed-limits";
        await f.Refresh();
        f.Service.Get().Effective.Should().BeNull();
        f.Service.ExplainSaved(LocalChoice(f)).Should().Be(ProviderSelectionAvailability.ModelChanged);
        (await f.Service.ResolveTurnAsync(static () => true, SessionProviderOverrides.Inherit, f.Token)).Tuple.Should().BeNull();
        f.Preferences.Value.For(ProviderService.Local).Should().Be(saved);
        f.Preferences.Writes.Should().Be(1);
    }

    [Fact]
    public async Task SchemaOneAppChoiceKeepsTheWholeRevisionRuleUntilTheUserExplicitlySavesAgain()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        f.Preferences.Value = new(ProviderService.Local, [Legacy()]);
        var bytes = f.Preferences.Value.Serialize();
        bytes.Should().StartWith("{\"Schema\":1,");
        await f.Refresh();
        f.Service.Get().Effective.Should().Be(Legacy());

        f.Catalogue.ExtraModels = ["unrelated-model"];
        f.Catalogue.Revision = 2;
        await f.Refresh();
        f.Service.Get().Effective.Should().BeNull();
        f.Service.ExplainSaved(LocalChoice(f)).Should().Be(ProviderSelectionAvailability.CatalogueChanged);
        f.Preferences.Value.Serialize().Should().Be(bytes);
        f.Preferences.Writes.Should().Be(0);

        (await f.Apply(ExactModelChoice(f))).Should().BeTrue();
        var saved = f.Preferences.Value.For(ProviderService.Local)!;
        ProviderProfileRules.SameChoice(saved, Legacy()).Should().BeTrue();
        ProviderProfileRules.IsSnapshotBound(saved).Should().BeFalse();
        f.Preferences.Value.Serialize().Should().StartWith("{\"Schema\":2,");
        f.Service.Get().Effective.Should().Be(saved);
    }

    [Fact]
    public async Task ChangedNoticeOrCostIsANonBlockingNoticeOnTheSavedChoice()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        (await f.Apply(f.TupleChoice())).Should().BeTrue();
        await f.Refresh();
        f.Service.SavedChoiceChanged(LocalChoice(f)).Should().BeFalse();

        f.Catalogue.Notice = "Retiring soon";
        await f.Refresh();
        f.Service.SavedChoiceChanged(LocalChoice(f)).Should().BeTrue();
        f.Service.ExplainSaved(LocalChoice(f)).Should().Be(ProviderSelectionAvailability.Available);
        f.Service.Get().Effective.Should().Be(f.Preferences.Value!.For(ProviderService.Local));

        var choice = LocalChoice(f);
        f.Service.HoldUnavailable();
        f.Service.SavedChoiceChanged(choice).Should().BeFalse();
    }

    [Fact]
    public async Task ReviewedModelThatExpiresBeforeItIsBoundIsRefusedWithoutAWrite()
    {
        await using var f = new ProviderProfileConfigurationFixture();
        f.Catalogue.Status = ProviderCatalogueStatus.Current;
        await f.Refresh();
        var model = f.Service.Models.Single();
        var reads = 0;
        f.Time.AfterRead = () => { if (++reads == 1) { f.Time.Now = f.Catalogue.Expiry; } };
        FluentActions.Invoking(() => f.Service.CreateTupleChoice(model, model.Reasoning[0], model.Context[0]))
            .Should().Throw<InvalidOperationException>().WithMessage("*no longer current*");
        f.Preferences.Writes.Should().Be(0);
    }

    [Fact]
    public async Task NativeComposerPickSavesAModelBoundChatChoiceThatOnlyTheChosenModelCanInvalidate()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        var draft = await f.Inspect();
        var plan = f.Service.PlanPick(draft, new(ProviderService.Local, new("exact-model")));
        plan.Desired!.Binding!.ModelBinding.Should().Be(TestModelBindings.For("exact-model"));
        await f.Service.ApplyNativeAsync(draft, plan.Desired, () => f.Eligible, f.Token);
        f.Snapshot.Desired.Serialize().Should().StartWith("{\"Schema\":2,");

        f.Profiles.Catalogue.ExtraModels = ["unrelated-model"];
        f.Profiles.Catalogue.Revision = 2;
        var later = await f.Inspect();
        later.Availability.Should().Be(ProviderSelectionAvailability.Available);
        ProviderProfileRules.SameChoice(later.Effective, plan.Desired.Binding).Should().BeTrue();
        f.Service.Discard(later);

        f.Profiles.Catalogue.BindingVariant = "changed-options";
        var changed = await f.Inspect();
        changed.Availability.Should().Be(ProviderSelectionAvailability.ModelChanged);
        changed.Effective.Should().BeNull();
        f.Service.Discard(changed);
    }

    [Fact]
    public async Task FieldChangeOverAModelBoundChatChoiceStartsFromTheCurrentSnapshot()
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        var draft = await f.Inspect();
        var plan = f.Service.PlanPick(draft, new(ProviderService.Local, new("exact-model")));
        await f.Service.ApplyNativeAsync(draft, plan.Desired!, () => f.Eligible, f.Token);
        var bound = await f.Inspect();
        bound.Effective!.ModelBinding.Should().NotBeNull();

        var proposal = f.Service.SelectField(bound, SessionProviderField.Reasoning, new("exact-effort"));
        proposal.Desired.Binding!.ModelBinding.Should().Be(bound.Effective.ModelBinding);
        ProviderProfileRules.IsSnapshotBound(proposal.Desired.Binding).Should().BeFalse();
        (await f.Service.Confirm(proposal, RequestOrigin.LocalUi, () => f.Eligible, f.Token)).Desired.Reasoning!.Value.Should().Be("exact-effort");
    }

    [Theory]
    [InlineData("stale-inherited-revision")]
    [InlineData("inherited-option")]
    [InlineData("missing-inherited")]
    public async Task SparseChatSelectionMustNameAndStillResolveTheReviewedChoice(string fault)
    {
        await using var f = new SessionProviderProfileConfigurationTests.Fixture(current: true);
        f.Profiles.Catalogue.FieldCatalogue = true;
        if (fault is "stale-inherited-revision") { f.Profiles.Preferences.Value = new(ProviderService.Local, [Legacy(revision: 2)]); }
        if (fault is "missing-inherited") { f.Profiles.Preferences.Value = new(ProviderService.Local, []); }
        var draft = await f.Inspect();
        var catalogue = draft.Catalogue!;
        var model = catalogue.Models.Single(item => item.Id == new ProviderChoiceId(fault is "inherited-option" ? "compatible-model" : "exact-model"));
        var field = fault is "inherited-option" ? SessionProviderField.Model : SessionProviderField.Reasoning;
        var reasoning = model.Reasoning.Single(item => item.Id == new ProviderChoiceId(fault is "inherited-option" ? "exact-effort" : "managed-effort"));

        FluentActions.Invoking(() => f.Service.Select(draft, field, model, reasoning, model.Context[0]))
            .Should().Throw<InvalidOperationException>().WithMessage("*does not resolve to the reviewed tuple*");
        f.Snapshot.Revision.Should().Be(0);
        f.Profiles.Preferences.Writes.Should().Be(0);
    }
}
