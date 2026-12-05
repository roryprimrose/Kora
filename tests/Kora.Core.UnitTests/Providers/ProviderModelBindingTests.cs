using AwesomeAssertions;
using Kora.Core.Dependencies;
using Kora.Core.Hosting;
using Kora.Core.Providers;

namespace Kora.Core.UnitTests.Providers;

public sealed class ProviderModelBindingTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly ProviderAccountId Account = new("account");

    private sealed record Spec(string Id, string[] Efforts, int Window = 4096, string Constraint = "", string? Notice = null,
        decimal? Cost = null, string? Label = null);

    private static readonly Spec Sonnet = new("sonnet", ["low", "high"]);
    private static readonly Spec Opus = new("opus", ["high"]);

    private static ProviderCatalogueModel Model(Spec spec, int index, long revision, ProviderAccountId? account = null)
    {
        ProviderProfileOption[] reasoning = [.. spec.Efforts.Select(effort => new ProviderProfileOption(new(effort), "Effort " + effort, false))];
        ProviderProfileOption[] context = [new(new("window"), "Window", false, spec.Window)];
        var binding = ProviderModelBinding.Compute(ProviderService.Claude, account ?? Account, new(spec.Id), reasoning, context, [spec.Constraint]);
        return new(new(spec.Id), spec.Label ?? "Label " + spec.Id,
            new(ModelProviderIdentity.Claude, new(new Guid(index + 1, 0, 0, new byte[8])), new(revision)), reasoning, context, binding,
            spec.Notice, spec.Cost);
    }

    private static ProviderCapabilityCatalogue Catalogue(long revision, params Spec[] specs) => Catalogue(revision, Account, specs);

    private static ProviderCapabilityCatalogue Catalogue(long revision, ProviderAccountId account, params Spec[] specs) =>
        new(ProviderService.Claude, ProviderCatalogueStatus.Current, account, new(revision), Now.AddMinutes(-1), Now.AddMinutes(1),
            [.. specs.Select((spec, index) => Model(spec, index, revision, account))]);

    private static ProviderCatalogueObservation Observation(ProviderCapabilityCatalogue claude) => new(LocalProviderInstallation.Installed,
    [
        Unavailable(ProviderService.Local), Unavailable(ProviderService.Copilot), claude, Unavailable(ProviderService.Codex),
    ]);

    private static ProviderCapabilityCatalogue Unavailable(ProviderService service) =>
        new(service, ProviderCatalogueStatus.Unavailable, null, new(1), Now.AddMinutes(-1), Now.AddMinutes(1), []);

    private static ProviderProfileTuple Snapshot(long revision = 1, string model = "sonnet", string effort = "high") =>
        new(ProviderService.Claude, Account, new(revision), new(model), new(effort), new("window"));

    private static ProviderProfileTuple Saved(string model = "sonnet", string effort = "high") =>
        ProviderProfileRules.Bind(Snapshot(model: model, effort: effort), Catalogue(1, Sonnet, Opus), Now)!;

    [Theory]
    [InlineData("added")]
    [InlineData("removed")]
    [InlineData("reordered")]
    [InlineData("relabelled")]
    [InlineData("notice")]
    [InlineData("cost")]
    public void SavedModelChoiceSurvivesUnrelatedCatalogueChangesWhileSchemaOneKeepsTheRevisionRule(string change)
    {
        var saved = Saved();
        var catalogue = change switch
        {
            "added" => Catalogue(2, Sonnet, Opus, new("haiku", ["low"])),
            "removed" => Catalogue(2, Sonnet),
            "reordered" => Catalogue(2, Opus, Sonnet),
            "relabelled" => Catalogue(2, Sonnet with { Label = "Sonnet renamed" }, Opus),
            "notice" => Catalogue(2, Sonnet with { Notice = "Retiring soon" }, Opus),
            _ => Catalogue(2, Sonnet with { Cost = 3m }, Opus),
        };

        ProviderProfileRules.Resolve(saved, catalogue, Now)!.Id.Value.Should().Be("sonnet");
        ProviderProfileRules.Explain(ProviderService.Claude, saved, Observation(catalogue), Now).Should().Be(ProviderSelectionAvailability.Available);
        ProviderProfileRules.Capture(saved, catalogue, Now).Should().Be(Snapshot(revision: 2));
        ProviderProfileRules.PresentationChanged(saved, catalogue, Now).Should().Be(change is "notice" or "cost");

        var legacy = Snapshot();
        ProviderProfileRules.Resolve(legacy, catalogue, Now).Should().BeNull();
        ProviderProfileRules.Explain(ProviderService.Claude, legacy, Observation(catalogue), Now).Should().Be(ProviderSelectionAvailability.CatalogueChanged);
        ProviderProfileRules.PresentationChanged(legacy, Catalogue(1, Sonnet with { Notice = "Retiring soon" }, Opus), Now).Should().BeFalse();
    }

    [Theory]
    [InlineData("removed", ProviderSelectionAvailability.ModelNotOffered)]
    [InlineData("chosen-option-removed", ProviderSelectionAvailability.OptionNotOffered)]
    [InlineData("option-added", ProviderSelectionAvailability.ModelChanged)]
    [InlineData("other-option-removed", ProviderSelectionAvailability.ModelChanged)]
    [InlineData("input-limit", ProviderSelectionAvailability.ModelChanged)]
    [InlineData("constraint", ProviderSelectionAvailability.ModelChanged)]
    [InlineData("account", ProviderSelectionAvailability.AccountChanged)]
    public void ChangesToTheChosenModelOrAccountFailClosedWithTheirReason(string change, ProviderSelectionAvailability expected)
    {
        var saved = Saved();
        var catalogue = change switch
        {
            "removed" => Catalogue(2, Opus),
            "chosen-option-removed" => Catalogue(2, Sonnet with { Efforts = ["low"] }, Opus),
            "option-added" => Catalogue(2, Sonnet with { Efforts = ["low", "high", "max"] }, Opus),
            "other-option-removed" => Catalogue(2, Sonnet with { Efforts = ["high"] }, Opus),
            "input-limit" => Catalogue(2, Sonnet with { Window = 8192 }, Opus),
            "constraint" => Catalogue(2, Sonnet with { Constraint = "vision=image" }, Opus),
            _ => Catalogue(2, new ProviderAccountId("other-account"), Sonnet, Opus),
        };

        ProviderProfileRules.Resolve(saved, catalogue, Now).Should().BeNull();
        ProviderProfileRules.Capture(saved, catalogue, Now).Should().BeNull();
        ProviderProfileRules.Bind(saved, catalogue, Now).Should().BeNull();
        ProviderProfileRules.PresentationChanged(saved, catalogue, Now).Should().BeFalse();
        ProviderProfileRules.Explain(ProviderService.Claude, saved, Observation(catalogue), Now).Should().Be(expected);
    }

    [Fact]
    public void DigestCoversSelectionSemanticsButNeverDisplayText()
    {
        ProviderProfileOption[] reasoning = [new(new("high"), "High", false)];
        ProviderProfileOption[] context = [new(new("window"), "Window", false, 4096)];
        string Digest(ProviderService service = ProviderService.Claude, string account = "account", string model = "sonnet",
            ProviderProfileOption[]? efforts = null, ProviderProfileOption[]? windows = null, string[]? constraints = null) =>
            ProviderModelBinding.Compute(service, new(account), new(model), efforts ?? reasoning, windows ?? context, constraints ?? ["a"]).Digest;
        var baseline = Digest();

        Digest().Should().Be(baseline);
        Digest(efforts: [reasoning[0] with { Label = "Relabelled" }], windows: [context[0] with { Label = "Relabelled" }]).Should().Be(baseline);
        new[]
        {
            Digest(service: ProviderService.Copilot), Digest(account: "other"), Digest(model: "opus"),
            Digest(efforts: [new(new("max"), "High", false)]), Digest(efforts: [reasoning[0], new(new("max"), "Max", false)]),
            Digest(efforts: [new(new("high"), "High", true)]), Digest(windows: [context[0] with { InputTokenLimit = 8192 }]),
            Digest(windows: [context[0] with { InputTokenLimit = null }]), Digest(constraints: ["b"]), Digest(constraints: ["a", ""]),
            Digest(constraints: []),
        }.Should().OnlyHaveUniqueItems().And.NotContain(baseline);

        var model = Model(Sonnet, 0, 1);
        var presentation = ProviderModelBinding.Presentation(model);
        ProviderModelBinding.Presentation(Model(Sonnet with { Label = "Renamed" }, 0, 1)).Should().Be(presentation);
        ProviderModelBinding.Presentation(Model(Sonnet with { Notice = "Retiring" }, 0, 1)).Should().NotBe(presentation);
        ProviderModelBinding.Presentation(Model(Sonnet with { Cost = 0 }, 0, 1)).Should().NotBe(presentation);
        FluentActions.Invoking(() => ProviderModelBinding.Presentation(null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ProviderModelBinding.Compute(ProviderService.Claude, null!, new("m"), [], [], [])).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => ProviderModelBinding.Compute(ProviderService.Claude, Account, null!, [], [], [])).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde")]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef0")]
    [InlineData("0123456789ABCDEF0123456789abcdef0123456789abcdef0123456789abcdef")]
    [InlineData("0123456789abcdeg0123456789abcdef0123456789abcdef0123456789abcdef")]
    public void BindingsAreExactLowercaseDigests(string? digest) =>
        FluentActions.Invoking(() => new ProviderModelBinding(digest!)).Should().Throw<InvalidDataException>();

    [Theory]
    [InlineData("unbound")]
    [InlineData("presentation-only")]
    [InlineData("binding-only")]
    [InlineData("presentation-text")]
    public void TuplesRequireABindingAndAMatchingPresentationFingerprint(string shape)
    {
        var saved = Saved();
        var tuple = shape switch
        {
            "unbound" => saved with { ModelBinding = null, ChosenPresentation = null },
            "presentation-only" => Snapshot() with { ChosenPresentation = saved.ChosenPresentation },
            "binding-only" => saved with { ChosenPresentation = null },
            _ => saved with { ChosenPresentation = "changed" },
        };
        FluentActions.Invoking(() => ProviderProfileRules.ValidateTuple(tuple)).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ProviderProfileRules.ValidateTuple(saved with { CatalogueRevision = new(1) })).Should().NotThrow();
        FluentActions.Invoking(() => ProviderProfileRules.ReplaceField(saved, ProviderProfileField.Model, new("opus")))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ProviderProfileRules.ReplaceField(saved with { CatalogueRevision = new(1) }, ProviderProfileField.Model, new("opus")))
            .Should().Throw<InvalidDataException>();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    public void CataloguesRequireOneDistinctBindingPerModel(string fault)
    {
        var sonnet = Model(Sonnet, 0, 1);
        var other = fault is "missing"
            ? new ProviderCatalogueModel(new("opus"), "Opus", Model(Opus, 1, 1).Selection, sonnet.Reasoning, sonnet.Context, null!)
            : new ProviderCatalogueModel(new("opus"), "Opus", Model(Opus, 1, 1).Selection, sonnet.Reasoning, sonnet.Context, sonnet.Binding);
        FluentActions.Invoking(() => new ProviderCapabilityCatalogue(ProviderService.Claude, ProviderCatalogueStatus.Current, Account, new(1),
            Now.AddMinutes(-1), Now.AddMinutes(1), [sonnet, other])).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void BindingCapturesTheExactChosenModelAndSameChoiceIgnoresBindings()
    {
        var catalogue = Catalogue(1, Sonnet with { Notice = "Notice", Cost = 2m }, Opus);
        var saved = ProviderProfileRules.Bind(Snapshot(), catalogue, Now)!;

        saved.CatalogueRevision.Should().Be(default(HostRevision));
        saved.ModelBinding.Should().Be(catalogue.Models[0].Binding);
        saved.ChosenPresentation.Should().Be(ProviderModelBinding.Presentation(catalogue.Models[0]));
        ProviderProfileRules.IsSnapshotBound(saved).Should().BeFalse();
        ProviderProfileRules.SameChoice(saved, Snapshot()).Should().BeTrue();
        ProviderProfileRules.SameChoice(saved, Snapshot(effort: "low")).Should().BeFalse();
        ProviderProfileRules.SameChoice(saved, Snapshot(model: "opus")).Should().BeFalse();
        ProviderProfileRules.SameChoice(saved, Snapshot() with { Account = new("other") }).Should().BeFalse();
        ProviderProfileRules.SameChoice(saved, Snapshot() with { Service = ProviderService.Copilot }).Should().BeFalse();
        ProviderProfileRules.SameChoice(saved, Snapshot() with { Context = new("other") }).Should().BeFalse();
        ProviderProfileRules.SameChoice(saved, null).Should().BeFalse();
        ProviderProfileRules.SameChoice(null, saved).Should().BeFalse();
        ProviderProfileRules.Bind(null, catalogue, Now).Should().BeNull();
        ProviderProfileRules.Capture(null, catalogue, Now).Should().BeNull();
        ProviderProfileRules.PresentationChanged(null, catalogue, Now).Should().BeFalse();
        ProviderProfileRules.PresentationChanged(saved, catalogue, Now).Should().BeFalse();
        ProviderProfileRules.PresentationChanged(saved, catalogue, Now.AddMinutes(1)).Should().BeFalse();
    }

    [Fact]
    public void CombiningKeepsEveryBindingAndRejectsConflicts()
    {
        var bound = Saved();
        var legacy = Snapshot();

        var union = ProviderProfileRules.Combine(bound, legacy)!;
        union.CatalogueRevision.Should().Be(legacy.CatalogueRevision);
        union.ModelBinding.Should().Be(bound.ModelBinding);
        union.ChosenPresentation.Should().Be(bound.ChosenPresentation);
        var reverse = ProviderProfileRules.Combine(legacy, bound)!;
        reverse.Should().Be(union);
        ProviderProfileRules.Combine(legacy, Snapshot(model: "opus"))!.Should().Be(legacy);
        // Another model's binding certifies only that model.
        ProviderProfileRules.Combine(legacy, Saved(model: "opus")).Should().Be(legacy);
        ProviderProfileRules.Combine(bound, Saved(model: "opus")).Should().Be(bound);
        ProviderProfileRules.Combine(bound, Snapshot(model: "opus")).Should().Be(bound with { CatalogueRevision = new(1) });

        ProviderProfileRules.Combine(legacy, Snapshot(revision: 2)).Should().BeNull();
        ProviderProfileRules.Combine(bound, bound with { ModelBinding = new(new string('0', 64)) }).Should().BeNull();
        ProviderProfileRules.Combine(bound, legacy with { Account = new("other") }).Should().BeNull();
        ProviderProfileRules.Combine(bound, legacy with { Service = ProviderService.Copilot }).Should().BeNull();
        FluentActions.Invoking(() => ProviderProfileRules.Combine(bound, legacy with { CatalogueRevision = default })).Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => ProviderProfileRules.Combine(legacy with { CatalogueRevision = default }, bound)).Should().Throw<InvalidDataException>();

        var catalogue = Catalogue(1, Sonnet, Opus);
        ProviderProfileRules.Resolve(union, catalogue, Now).Should().NotBeNull();
        ProviderProfileRules.Resolve(union, Catalogue(2, Sonnet, Opus), Now).Should().BeNull();
        ProviderProfileRules.Explain(ProviderService.Claude, union, Observation(Catalogue(2, Sonnet, Opus)), Now)
            .Should().Be(ProviderSelectionAvailability.CatalogueChanged);
        ProviderProfileRules.Explain(ProviderService.Claude, union, Observation(Catalogue(1, Sonnet with { Window = 1 }, Opus)), Now)
            .Should().Be(ProviderSelectionAvailability.ModelChanged);
    }

    [Fact]
    public void PreferencesKeepSchemaOneBytesUntilAnExplicitModelBoundSave()
    {
        const string legacy = "{\"Schema\":1,\"Service\":3,\"Tuples\":[{\"Service\":3,\"Account\":{\"Value\":\"account\"},"
            + "\"CatalogueRevision\":{\"Value\":1},\"Model\":{\"Value\":\"sonnet\"},\"Reasoning\":{\"Value\":\"high\"},\"Context\":{\"Value\":\"window\"}}]}";
        var parsed = ProviderProfilePreferences.Parse(legacy);
        parsed.For(ProviderService.Claude).Should().Be(Snapshot());
        parsed.Serialize().Should().Be(legacy);
        parsed.Select(ProviderService.Local).Serialize().Should().StartWith("{\"Schema\":1,");

        var saved = Saved();
        var mixed = new ProviderProfilePreferences(ProviderService.Claude,
            [Snapshot() with { Service = ProviderService.Local }, saved]);
        var text = mixed.Serialize();
        text.Should().StartWith("{\"Schema\":2,").And.Contain("\"ModelBinding\":{\"Digest\":\"" + saved.ModelBinding!.Digest + "\"}")
            .And.Contain("\"ChosenPresentation\":\"" + saved.ChosenPresentation + "\"");
        var reparsed = ProviderProfilePreferences.Parse(text);
        reparsed.Serialize().Should().Be(text);
        reparsed.For(ProviderService.Claude).Should().Be(saved);
        reparsed.For(ProviderService.Local)!.CatalogueRevision.Should().Be(new HostRevision(1));
        reparsed.For(ProviderService.Local)!.ModelBinding.Should().BeNull();
        reparsed.Reset(ProviderService.Claude).Serialize().Should().StartWith("{\"Schema\":1,");
    }

    [Theory]
    [InlineData("schema-one-binding")]
    [InlineData("schema-two-legacy-only")]
    [InlineData("schema-three")]
    [InlineData("uppercase-digest")]
    [InlineData("short-digest")]
    [InlineData("missing-presentation")]
    [InlineData("presentation-without-binding")]
    [InlineData("unknown-binding-member")]
    [InlineData("zero-revision")]
    [InlineData("explicit-null")]
    [InlineData("unbound")]
    public void MalformedSchemaTwoPreferencesFailClosed(string fault)
    {
        var saved = Saved();
        var text = new ProviderProfilePreferences(ProviderService.Claude, [saved]).Serialize();
        var digest = saved.ModelBinding!.Digest;
        var binding = "\"ModelBinding\":{\"Digest\":\"" + digest + "\"}";
        var presentation = ",\"ChosenPresentation\":\"" + saved.ChosenPresentation + "\"";
        var mutated = fault switch
        {
            "schema-one-binding" => text.Replace("\"Schema\":2", "\"Schema\":1", StringComparison.Ordinal),
            "schema-two-legacy-only" => new ProviderProfilePreferences(ProviderService.Claude, [Snapshot()]).Serialize()
                .Replace("\"Schema\":1", "\"Schema\":2", StringComparison.Ordinal),
            "schema-three" => text.Replace("\"Schema\":2", "\"Schema\":3", StringComparison.Ordinal),
            "uppercase-digest" => text.Replace(digest, digest.ToUpperInvariant(), StringComparison.Ordinal),
            "short-digest" => text.Replace(digest, digest[1..], StringComparison.Ordinal),
            "missing-presentation" => text.Replace(presentation, string.Empty, StringComparison.Ordinal),
            "presentation-without-binding" => text.Replace(binding + ",", string.Empty, StringComparison.Ordinal),
            "unknown-binding-member" => text.Replace("{\"Digest\"", "{\"Extra\":1,\"Digest\"", StringComparison.Ordinal),
            "zero-revision" => text.Replace("\"Model\":{", "\"CatalogueRevision\":{\"Value\":0},\"Model\":{", StringComparison.Ordinal),
            "explicit-null" => text.Replace("\"Model\":{", "\"CatalogueRevision\":null,\"Model\":{", StringComparison.Ordinal),
            _ => text.Replace("," + binding + presentation, string.Empty, StringComparison.Ordinal),
        };
        mutated.Should().NotBe(text);
        FluentActions.Invoking(() => ProviderProfilePreferences.Parse(mutated)).Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void SessionPolicyKeepsSchemaOneBytesAndUsesSchemaTwoForModelBindings()
    {
        var legacy = Snapshot();
        var legacyPolicy = new SessionProviderOverrides(ProviderService.Claude, legacy.Model, legacy.Reasoning, legacy.Context, legacy);
        legacyPolicy.Serialize().Should().Be("{\"Schema\":1,\"Service\":3,\"Model\":{\"Value\":\"sonnet\"},\"Reasoning\":{\"Value\":\"high\"},"
            + "\"Context\":{\"Value\":\"window\"},\"Binding\":{\"Service\":3,\"Account\":{\"Value\":\"account\"},\"CatalogueRevision\":{\"Value\":1},"
            + "\"Model\":{\"Value\":\"sonnet\"},\"Reasoning\":{\"Value\":\"high\"},\"Context\":{\"Value\":\"window\"}}}");
        SessionProviderOverrides.Parse(legacyPolicy.Serialize()).Binding.Should().Be(legacy);

        var saved = Saved();
        var bound = new SessionProviderOverrides(ProviderService.Claude, saved.Model, saved.Reasoning, saved.Context, saved);
        var text = bound.Serialize();
        text.Should().StartWith("{\"Schema\":2,");
        SessionProviderOverrides.Parse(text).Binding.Should().Be(saved);
        FluentActions.Invoking(() => SessionProviderOverrides.Parse(text.Replace("\"Schema\":2", "\"Schema\":1", StringComparison.Ordinal)))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => SessionProviderOverrides.Parse(legacyPolicy.Serialize().Replace("\"Schema\":1", "\"Schema\":2", StringComparison.Ordinal)))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => SessionProviderOverrides.Parse(text.Replace(saved.ModelBinding!.Digest, new string('A', 64), StringComparison.Ordinal)))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => SessionProviderOverrides.Parse(text.Replace("\"Schema\":2", "\"Schema\":3", StringComparison.Ordinal)))
            .Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void SparseSessionFieldsKeepInheritedSchemaOneBindingsAndRejectConflicts()
    {
        var legacyApp = new ProviderProfilePreferences(ProviderService.Claude, [Snapshot(effort: "low")]);
        var saved = Saved();
        var reasoningOnly = SessionProviderOverrides.Inherit.Select(saved, SessionProviderField.Reasoning);

        var effective = reasoningOnly.ResolveDesired(legacyApp)!;
        ProviderProfileRules.SameChoice(effective, Snapshot()).Should().BeTrue();
        effective.CatalogueRevision.Should().Be(new HostRevision(1));
        effective.ModelBinding.Should().Be(saved.ModelBinding);
        reasoningOnly.Explain(legacyApp, Observation(Catalogue(1, Sonnet, Opus)), Now).Should().Be(ProviderSelectionAvailability.Available);
        reasoningOnly.Explain(legacyApp, Observation(Catalogue(2, Sonnet, Opus)), Now).Should().Be(ProviderSelectionAvailability.CatalogueChanged);

        var boundApp = new ProviderProfilePreferences(ProviderService.Claude, [Saved(effort: "low")]);
        reasoningOnly.ResolveDesired(boundApp).Should().Be(saved);
        reasoningOnly.Explain(boundApp, Observation(Catalogue(2, Sonnet, Opus, new("haiku", ["low"]))), Now)
            .Should().Be(ProviderSelectionAvailability.Available);
        var drifted = new ProviderProfilePreferences(ProviderService.Claude, [Saved(effort: "low") with { ModelBinding = new(new string('0', 64)) }]);
        reasoningOnly.ResolveDesired(drifted).Should().BeNull();
        reasoningOnly.Explain(drifted, Observation(Catalogue(1, Sonnet, Opus)), Now).Should().Be(ProviderSelectionAvailability.SessionChoiceConflict);

        // Preserving a schema-1 explicit field keeps its revision; a different model binding is never merged.
        var legacyReasoning = new SessionProviderOverrides(reasoning: Snapshot().Reasoning, context: Snapshot().Context, binding: Snapshot());
        var merged = legacyReasoning.Select(saved, SessionProviderField.Reasoning);
        merged.Binding!.CatalogueRevision.Should().Be(new HostRevision(1));
        merged.Binding.ModelBinding.Should().Be(saved.ModelBinding);
        merged.Serialize().Should().StartWith("{\"Schema\":2,");
        SessionProviderOverrides.Parse(merged.Serialize()).Binding.Should().Be(merged.Binding);
        var boundReasoning = SessionProviderOverrides.Inherit.Select(saved, null);
        FluentActions.Invoking(() => boundReasoning.Select(saved with { ModelBinding = new(new string('0', 64)) }, SessionProviderField.Reasoning))
            .Should().Throw<InvalidDataException>();
        FluentActions.Invoking(() => boundReasoning.Select(Saved(model: "opus"), SessionProviderField.Reasoning))
            .Should().Throw<InvalidDataException>();
    }
}
