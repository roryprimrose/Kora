using System.Text;

using AwesomeAssertions;

using Kora.Application.Configuration;
using Kora.Core.Providers;
using Kora.Windows.Dependencies;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Windows.IntegrationTests.Dependencies;

public sealed class WindowsOllamaModelSourceTests
{
    [Theory]
    [InlineData("verified")]
    [InlineData("new-off")]
    [InlineData("schema-one")]
    [InlineData("digest")]
    [InlineData("account")]
    [InlineData("context")]
    [InlineData("expired")]
    [InlineData("revoked")]
    public async Task Only_the_closed_legacy_binding_under_the_same_live_receipt_can_upgrade(string condition)
    {
        using var f = new Fixture();
        var receipt = (await f.Source.ReadAsync(Token))!;
        var catalogue = receipt.Catalogue;
        var model = catalogue.Models.Single();
        model.Reasoning.Select(option => option.Id.Value).Should().Equal("default", "off");
        ProviderProfileRules.Prefill(model.Reasoning, null)!.Id.Value.Should().Be("default");
        var digest = condition is "digest" ? OtherDigest : receipt.Digests[Model];
        var legacy = ProviderModelBinding.Compute(ProviderService.Local, catalogue.Account!, model.Id,
            [new(new("off"), "Off", false)], [new(new("bounded"), "Host bounded", true)], ["digest=" + digest.ToUpperInvariant()]);
        var previous = condition is "schema-one"
            ? new ProviderProfileTuple(ProviderService.Local, catalogue.Account!, catalogue.Revision, model.Id, new("off"), new("bounded"))
            : new ProviderProfileTuple(ProviderService.Local, condition is "account" ? new("other") : catalogue.Account!, default,
                model.Id, new("off"), new(condition is "context" ? "other" : "bounded"),
                condition is "new-off" ? model.Binding : legacy, ProviderModelBinding.Presentation(model));
        if (condition is "expired") { f.Time.Now = f.Time.Now.AddHours(2); }
        if (condition is "revoked") { f.Source.Dispose(); }
        var upgraded = f.Source.UpgradeLegacyThinking(previous, catalogue);
        if (condition is not "verified") { upgraded.Should().BeNull(); return; }
        upgraded!.Reasoning.Value.Should().Be("default");
        upgraded.Model.Should().Be(previous.Model);
        upgraded.Account.Should().Be(previous.Account);
        upgraded.Context.Should().Be(previous.Context);
        upgraded.ModelBinding.Should().Be(model.Binding);
        f.Source.UpgradeLegacyThinking(upgraded, catalogue).Should().BeNull();
        var clone = new ProviderCapabilityCatalogue(catalogue.Service, catalogue.Status, catalogue.Account, catalogue.Revision,
            catalogue.ObservedAt, catalogue.ValidUntil, catalogue.Models);
        f.Source.UpgradeLegacyThinking(previous, clone).Should().BeNull();
    }

    internal const string Model = "deterministic-fake:one";
    internal const string OtherModel = "deterministic-fake:two";
    private const string OtherDigest = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Metadata_checks_keep_the_authoritative_unexpired_receipt_without_renewal_or_clone()
    {
        using var f = new Fixture();
        var changes = 0;
        f.Source.Changed += (_, _) => changes++;
        var first = (await f.Source.ReadMetadataAsync(Token))!;
        var expiry = first.Catalogue.ValidUntil;
        var finds = f.Runtime.Finds;
        f.Source.ReadCurrent().Should().BeSameAs(first);
        f.Runtime.Finds.Should().Be(finds);
        f.Time.Now += TimeSpan.FromMinutes(51);
        var metadata = (await ((IWindowsOllamaModelSource)f.Source).ReadMetadataAsync(Token))!;
        metadata.Should().BeSameAs(first);
        metadata.Catalogue.Should().BeSameAs(first.Catalogue);
        metadata.Catalogue.ValidUntil.Should().Be(expiry);
        changes.Should().Be(1);
        var execution = (await f.Source.ReadAsync(Token))!;
        execution.Should().NotBeSameAs(first);
        f.Source.ReadCurrent().Should().BeSameAs(execution);
        first.Revoked.IsCancellationRequested.Should().BeFalse();
        changes.Should().Be(2);
    }

    [Fact]
    public async Task The_running_runtime_and_its_installed_models_issue_one_stable_receipt()
    {
        using var f = new Fixture();
        f.Runtime.Metadata = new("fake-runtime", [new(OtherModel, OtherDigest), new("bad name", OtherDigest),
            new(Model, WindowsOllamaRuntimeResolverTests.Digest)]);
        var receipt = (await f.Source.ReadAsync(Token))!;
        (await f.Source.ReadAsync(Token)).Should().BeSameAs(receipt);
        receipt.Digests.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [Model] = WindowsOllamaRuntimeResolverTests.Digest,
            [OtherModel] = OtherDigest,
        });
        receipt.RuntimeVersion.Should().Be("fake-runtime");
        receipt.Runtime.Should().Be(f.Runtime.Identity);
        receipt.Catalogue.Service.Should().Be(ProviderService.Local);
        receipt.Catalogue.Status.Should().Be(ProviderCatalogueStatus.Current);
        receipt.Catalogue.Account.Should().Be(f.Runtime.ObserveAccount());
        receipt.Catalogue.Revision.Value.Should().Be(1);
        receipt.Catalogue.Models.Select(model => model.Id.Value).Should().Equal(Model, OtherModel);
        receipt.Catalogue.Models.Select(model => model.Label).Should().Equal(Model, OtherModel);
        receipt.Catalogue.Models.Select(model => model.Selection).Should().OnlyHaveUniqueItems();
        f.Runtime.Finds.Should().Be(1);
        receipt.Revoked.IsCancellationRequested.Should().BeFalse();
    }

    [Theory]
    [InlineData("runtime-missing")]
    [InlineData("metadata-missing")]
    [InlineData("no-models")]
    [InlineData("no-valid-model")]
    public async Task An_unavailable_runtime_or_model_returns_nothing_and_revokes_the_previous_receipt(string fault)
    {
        using var f = new Fixture();
        var receipt = (await f.Source.ReadAsync(Token))!;
        switch (fault)
        {
            case "runtime-missing": f.Runtime.Current = false; f.Runtime.Identity = null; break;
            case "metadata-missing": f.Runtime.Metadata = null; break;
            case "no-models": f.Runtime.Metadata = new("fake-runtime", []); break;
            default: f.Runtime.Metadata = new("fake-runtime", [new("bad name", OtherDigest)]); break;
        }
        (await f.Source.ReadAsync(Token)).Should().BeNull();
        receipt.Revoked.IsCancellationRequested.Should().BeTrue();
    }

    [Theory]
    [InlineData("process")]
    [InlineData("version")]
    [InlineData("digest")]
    [InlineData("added")]
    [InlineData("removed")]
    [InlineData("account")]
    [InlineData("expired")]
    public async Task A_changed_runtime_model_or_choice_revokes_and_replaces_the_receipt(string change)
    {
        using var f = new Fixture();
        f.Runtime.Metadata = new("fake-runtime", [new(Model, WindowsOllamaRuntimeResolverTests.Digest), new(OtherModel, OtherDigest)]);
        var receipt = (await f.Source.ReadAsync(Token))!;
        switch (change)
        {
            case "process":
                f.Runtime.Current = false;
                f.Runtime.Identity = new(4343, f.Time.Now, @"C:\fake\ollama.exe", WindowsOllamaRuntimeResolverTests.Digest);
                break;
            case "version": f.Runtime.Metadata = f.Runtime.Metadata with { Version = "newer-runtime" }; break;
            case "digest": f.Runtime.Metadata = new("fake-runtime", [new(Model, OtherDigest)]); break;
            case "added": f.Runtime.Metadata = f.Runtime.Metadata with { Models = [.. f.Runtime.Metadata.Models, new("deterministic-fake:three", OtherDigest)] }; break;
            case "removed": f.Runtime.Metadata = new("fake-runtime", [new(Model, WindowsOllamaRuntimeResolverTests.Digest)]); break;
            case "account": f.Runtime.Account = new("another-account"); break;
            default: f.Time.Now = f.Time.Now.AddHours(2); break;
        }
        var replacement = (await f.Source.ReadAsync(Token))!;
        replacement.Should().NotBeSameAs(receipt);
        receipt.Revoked.IsCancellationRequested.Should().BeTrue();
        replacement.Revoked.IsCancellationRequested.Should().BeFalse();
        if (change is "removed") { replacement.Catalogue.Models.Should().ContainSingle().Which.Id.Value.Should().Be(Model); }
    }

    [Fact]
    public async Task A_receipt_near_expiry_is_replaced_while_running_work_keeps_the_old_one_until_it_lapses()
    {
        using var f = new Fixture();
        var first = (await f.Source.ReadAsync(Token))!;
        f.Time.Now = f.Time.Now.AddMinutes(51);
        var second = (await f.Source.ReadAsync(Token))!;
        second.Should().NotBeSameAs(first);
        first.Revoked.IsCancellationRequested.Should().BeFalse();
        first.IsCurrent(f.Time.Now).Should().BeTrue();
        second.Catalogue.Models[0].Id.Should().Be(first.Catalogue.Models[0].Id);
        second.Catalogue.Revision.Should().Be(first.Catalogue.Revision);
        f.Time.Now = f.Time.Now.AddMinutes(51);
        var third = (await f.Source.ReadAsync(Token))!;
        third.Should().NotBeSameAs(second);
        first.Revoked.IsCancellationRequested.Should().BeTrue();
        second.Revoked.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task At_most_the_catalogue_limit_of_installed_models_is_listed()
    {
        using var f = new Fixture();
        f.Runtime.Metadata = new("fake-runtime", Enumerable.Range(0, WindowsOllamaModelSource.MaximumModels + 1)
            .Select(index => new WindowsOllamaInstalledModel(FormattableString.Invariant($"model:{index:D3}"), OtherDigest)).ToArray());
        var receipt = (await f.Source.ReadAsync(Token))!;
        receipt.Catalogue.Models.Should().HaveCount(WindowsOllamaModelSource.MaximumModels);
        receipt.Catalogue.Models[^1].Id.Value.Should().Be("model:063");
    }

    [Fact]
    public async Task Disposal_revokes_the_receipt_and_rejects_later_reads()
    {
        var f = new Fixture();
        var receipt = (await f.Source.ReadAsync(Token))!;
        f.Source.Dispose();
        f.Source.Dispose();
        receipt.Revoked.IsCancellationRequested.Should().BeTrue();
        await f.Source.Invoking(source => source.ReadAsync(Token)).Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public async Task A_cancelled_read_does_not_observe_the_runtime()
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await f.Source.Invoking(source => source.ReadAsync(cancellation.Token)).Should().ThrowAsync<OperationCanceledException>();
        f.Runtime.Finds.Should().Be(0);
    }

    [Fact]
    public void Native_model_lists_keep_only_exactly_named_models_and_reject_ambiguity()
    {
        var digest = WindowsOllamaRuntimeResolverTests.Digest;
        OllamaToolWire.ReadModels(Encoding.UTF8.GetBytes($$"""
            {"models":[{"name":"{{Model}}","digest":"sha256:{{digest}}","size":1},{"name":"bad name","digest":"{{digest}}"},{"name":"x:y","digest":"short"}]}
            """)).Should().Equal(new WindowsOllamaInstalledModel(Model, digest));
        var duplicate = () => OllamaToolWire.ReadModels(Encoding.UTF8.GetBytes(
            $$"""{"models":[{"name":"a","digest":"{{digest}}"},{"name":"a","digest":"{{digest}}"}]}"""));
        duplicate.Should().Throw<InvalidDataException>();
        var malformed = () => OllamaToolWire.ReadModels(Encoding.UTF8.GetBytes("""{"models":["a"]}"""));
        malformed.Should().Throw<InvalidDataException>();
        var notList = () => OllamaToolWire.ReadModels(Encoding.UTF8.GetBytes("""{"models":{}}"""));
        notList.Should().Throw<InvalidDataException>();
        OllamaToolWire.ReadVersion(Encoding.UTF8.GetBytes("""{"version":"0.35.1"}""")).Should().Be("0.35.1");
        var blank = () => OllamaToolWire.ReadVersion(Encoding.UTF8.GetBytes("""{"version":" "}"""));
        blank.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public async Task Actual_observation_reads_nothing_from_a_process_that_is_not_the_running_runtime()
    {
        var observation = new WindowsOllamaRuntimeObservation(NullLogger<WindowsOllamaRuntimeObservation>.Instance);
        observation.ObserveAccount().Value.Should().StartWith("windows.");
        var absent = new WindowsOllamaRuntimeIdentity(int.MaxValue, DateTimeOffset.UtcNow, @"C:\fake\ollama.exe",
            WindowsOllamaRuntimeResolverTests.Digest);
        (await observation.IsCurrentAsync(absent, Token)).Should().BeFalse();
        (await observation.ReadAsync(absent, Token)).Should().BeNull();
    }

    internal sealed class Fixture : IDisposable
    {
        internal WindowsOllamaRuntimeResolverTests.Clock Time { get; } = new();
        internal Runtime Runtime { get; }
        internal WindowsOllamaModelSource Source { get; }

        internal Fixture()
        {
            Runtime = new(Time.Now);
            Source = new(Runtime, Time, NullLogger<WindowsOllamaModelSource>.Instance);
        }

        public void Dispose() => Source.Dispose();
    }

    internal sealed class Runtime(DateTimeOffset startedAt) : IWindowsOllamaRuntimeObservation
    {
        internal WindowsOllamaRuntimeIdentity? Identity = new(4242, startedAt, @"C:\fake\ollama.exe", WindowsOllamaRuntimeResolverTests.Digest);
        internal WindowsOllamaRuntimeMetadata? Metadata = new("fake-runtime", [new(Model, WindowsOllamaRuntimeResolverTests.Digest)]);
        internal ProviderAccountId Account = new("fake-account");
        internal bool Current = true;
        internal int Finds;

        public ProviderAccountId ObserveAccount() => Account;

        public Task<WindowsOllamaRuntimeIdentity?> FindAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Finds++;
            return Task.FromResult(Identity);
        }

        public Task<bool> IsCurrentAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Current && runtime == Identity);
        }

        public Task<WindowsOllamaRuntimeMetadata?> ReadAsync(WindowsOllamaRuntimeIdentity runtime, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(runtime == Identity ? Metadata : null);
        }
    }

    internal sealed class MemoryPreferences : IPreferenceStore
    {
        internal Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        public string? ReadText(string fileName) => Values.GetValueOrDefault(fileName);
        public string[]? ReadLines(string fileName) => throw new NotSupportedException();
        public void WriteText(string fileName, string contents) => Values[fileName] = contents;
        public void WriteLines(string fileName, IEnumerable<string> contents) => throw new NotSupportedException();
        public void Delete(string fileName) => Values.Remove(fileName);
    }
}
