using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;

using AwesomeAssertions;

using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Providers;
using Kora.Testing;
using Kora.Windows.Dependencies;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32.SafeHandles;
using ProcessProof = Kora.Windows.Dependencies.WindowsOllamaToolProcessObservation;

namespace Kora.Windows.IntegrationTests.Dependencies;

[Collection("Host tracing")]
public sealed class WindowsOllamaRuntimeResolverTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    internal const string Digest = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [Fact]
    public async Task Process_proof_reports_only_its_terminal_state_and_duration_under_the_host()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "Kora.Windows",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
        };
        ActivitySource.AddActivityListener(listener);
        using var root = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.LocalUi), HostActivityLayer.Windows, HostOperation.Runtime);
        using var timings = new ModelDispatchMeasurements();
        var platform = new ListenerPlatform();
        var result = await ProcessProof.ObserveAsync(null, Token, platform);
        result.Identity.Should().NotBeNull();
        platform.ListenerPid++;
        (await ProcessProof.ObserveAsync(result.Identity, Token, platform)).Identity.Should().BeNull();
        platform.ListenerPid--;
        using var cancelled = new CancellationTokenSource();
        platform.OnRead = cancelled.Cancel;
        var observe = () => ProcessProof.ObserveAsync(null, cancelled.Token, platform);
        await observe.Should().ThrowAsync<OperationCanceledException>();

        var samples = timings.Read(root.Request);
        samples.Should().OnlyContain(item => item.Stage == "OllamaProcessProof" && item.Duration >= 0);
        samples.Select(item => item.Outcome).Should().Equal("Completed", "Failed", "Cancelled");
    }

    [Theory]
    [InlineData("stable")]
    [InlineData("registration")]
    [InlineData("binding")]
    public async Task A_restored_model_digest_cannot_reactivate_a_revoked_execution_receipt(string change)
    {
        using var f = new Fixture();
        var runtime = new WindowsOllamaModelSourceTests.Runtime(f.Time.Now);
        var original = runtime.Metadata!;
        using var source = new WindowsOllamaModelSource(runtime, f.Time, NullLogger<WindowsOllamaModelSource>.Instance);
        var receipt = (await source.ReadAsync(Token))!;
        var model = receipt.Catalogue.Models.Single();
        var profile = f.Profile with { Account = receipt.Catalogue.Account!, CatalogueRevision = receipt.Catalogue.Revision };
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi), model.Selection);
        var replaced = original with { Models = [new(model.Id.Value, new string('b', 64))] };
        var resolver = new WindowsOllamaRuntimeResolver(source, f, f.Time, NullLogger<WindowsOllamaRuntimeResolver>.Instance,
            (expected, token) =>
            {
                // The process remains identical while the installed model changes back between metadata reads.
                runtime.Metadata = original;
                return runtime.IsCurrentAsync(expected, token);
            });

        if (change is "registration") { runtime.Metadata = replaced; }
        var registered = await resolver.ResolveAsync(model.Selection, profile, Token);
        if (change is "registration") { registered.Should().BeNull(); }
        else { registered.Should().BeSameAs(receipt); }
        if (change is "binding") { runtime.Metadata = replaced; }
        var binding = await resolver.BindAsync(receipt, provenance, profile, static () => true, Token);

        var latest = source.ReadCurrent()!;
        latest.Digests[model.Id.Value].Should().Be(Digest);
        if (change is "stable")
        {
            latest.Should().BeSameAs(receipt);
            binding!.IsAdmitted().Should().BeTrue();
            receipt.Revoked.IsCancellationRequested.Should().BeFalse();
        }
        else
        {
            latest.Should().NotBeSameAs(receipt);
            receipt.Revoked.IsCancellationRequested.Should().BeTrue();
            binding.Should().BeNull();
        }
    }

    [Fact]
    public async Task Limited_query_of_the_listener_owner_admits_models_but_a_changed_owner_cannot_reuse_the_receipt()
    {
        using var f = new Fixture();
        var platform = new ListenerPlatform();
        var proof = await ProcessProof.ObserveAsync(null, Token, platform);
        proof.Stage.Should().Be(ProcessProof.Check.Verified);
        var runtime = new WindowsOllamaModelSourceTests.Runtime(f.Time.Now) { Identity = proof.Identity };
        using var source = new WindowsOllamaModelSource(runtime, f.Time, NullLogger<WindowsOllamaModelSource>.Instance);
        var resolver = new WindowsOllamaRuntimeResolver(source, f, f.Time, NullLogger<WindowsOllamaRuntimeResolver>.Instance,
            async (expected, token) => (await ProcessProof.ObserveAsync(expected, token, platform)).Identity is not null);

        var current = (await resolver.ObserveAsync(Token)).For(ProviderService.Local);
        current.Status.Should().Be(ProviderCatalogueStatus.Current);
        current.Models.Should().ContainSingle().Which.Id.Value.Should().Be(WindowsOllamaModelSourceTests.Model);
        source.ReadCurrent()!.Catalogue.Should().BeSameAs(current);
        platform.Handles.Should().OnlyContain(handle => handle.IsClosed);

        platform.ListenerPid = 4343;
        var refused = (await resolver.ObserveAsync(Token)).For(ProviderService.Local);
        refused.Status.Should().Be(ProviderCatalogueStatus.Unavailable);
        refused.Models.Should().BeEmpty();
    }

    [Fact]
    public async Task Discovery_rejects_a_denied_process_query_and_distinguishes_the_native_failure()
    {
        var platform = new ListenerPlatform { DenyImage = true };
        var proof = await ProcessProof.ObserveAsync(null, Token, platform);
        proof.Identity.Should().BeNull();
        proof.Stage.Should().Be(ProcessProof.Check.ImagePath);
        proof.NativeError.Should().Be(5);
        platform.Handles.Should().ContainSingle().Which.IsClosed.Should().BeTrue();
        platform.ExecutableReads.Should().Be(0);
    }

    [Fact]
    public async Task The_same_pid_cannot_hide_a_changed_process_user_session_image_or_listener()
    {
        var original = (await ProcessProof.ObserveAsync(null, Token, new ListenerPlatform())).Identity!;
        async Task Refused(ListenerPlatform platform, ProcessProof.Check stage)
        {
            var proof = await ProcessProof.ObserveAsync(original, Token, platform);
            proof.Identity.Should().BeNull();
            proof.Stage.Should().Be(stage);
            platform.Handles.Should().ContainSingle().Which.IsClosed.Should().BeTrue();
        }
        await Refused(new() { Sid = "different" }, ProcessProof.Check.User);
        await Refused(new() { Session = 2 }, ProcessProof.Check.Session);
        await Refused(new() { Path = @"C:\other\ollama.exe" }, ProcessProof.Check.ImagePath);
        await Refused(new() { Started = original.StartedAt.AddTicks(1) }, ProcessProof.Check.CreationTime);
        await Refused(new() { Image = [4, 5] }, ProcessProof.Check.Digest);
        await Refused(new() { ReplaceDuringHash = true }, ProcessProof.Check.ListenerOwner);
        await Refused(new() { ExitDuringHash = true }, ProcessProof.Check.ProcessLifetime);
    }

    [Fact]
    public async Task Each_executable_proof_reads_the_entire_image_in_fewer_operations_and_detects_a_changed_tail()
    {
        var image = new byte[1024 * 1024 + 137];
        image[^1] = 1;
        var baseline = new CountingImage(image);
        await using var buffered = new BufferedStream(baseline, 64 * 1024);
        var digest = await SHA256.HashDataAsync(buffered, Token);
        var platform = new ListenerPlatform { Image = image };

        var first = await ProcessProof.ObserveAsync(null, Token, platform);
        first.Identity!.ExecutableSha256.Should().Be(Convert.ToHexString(digest));
        var verified = platform.LastImage!;
        baseline.Stats.BytesRead.Should().Be(image.Length);
        verified.BytesRead.Should().Be(image.Length);
        verified.Reads.Should().BeLessThan(baseline.Stats.Reads);
        TestContext.Current.TestOutputHelper!.WriteLine("Executable bytes per proof: {0}; reads including EOF: {1} buffered, {2} pooled.",
            image.Length, baseline.Stats.Reads, verified.Reads);
        verified.Disposed.Should().BeTrue();

        image[^1] = 2;
        var changed = await ProcessProof.ObserveAsync(first.Identity, Token, platform);
        changed.Stage.Should().Be(ProcessProof.Check.Digest);
        changed.Identity.Should().BeNull();
        platform.LastImage.Should().NotBeSameAs(verified);
        platform.LastImage!.BytesRead.Should().Be(image.Length);
        platform.LastImage.Disposed.Should().BeTrue();
        platform.Handles.Should().OnlyContain(handle => handle.IsClosed);
    }

    [Fact]
    public async Task Short_executable_reads_continue_to_eof_and_a_later_read_failure_refuses_identity()
    {
        var image = new byte[100_003];
        image[40_000] = 1;
        image[^1] = 2;
        var platform = new ListenerPlatform { Image = image, MaximumRead = 40_000 };
        var proof = await ProcessProof.ObserveAsync(null, Token, platform);
        proof.Identity!.ExecutableSha256.Should().Be(Convert.ToHexString(SHA256.HashData(image)));
        platform.LastImage!.BytesRead.Should().Be(image.Length);

        var reads = 0;
        platform.OnRead = () => { if (++reads == 2) { throw new IOException(); } };
        var failed = await ProcessProof.ObserveAsync(proof.Identity, Token, platform);
        failed.Stage.Should().Be(ProcessProof.Check.Executable);
        failed.Identity.Should().BeNull();
        platform.LastImage!.Disposed.Should().BeTrue();
        platform.Handles.Should().OnlyContain(handle => handle.IsClosed);
    }

    [Fact]
    public async Task Cancellation_during_an_executable_read_releases_the_image_and_process_without_issuing_identity()
    {
        using var cancellation = new CancellationTokenSource();
        var platform = new ListenerPlatform { Image = new byte[1024 * 1024], OnRead = cancellation.Cancel };
        var observe = () => ProcessProof.ObserveAsync(null, cancellation.Token, platform);
        await observe.Should().ThrowAsync<OperationCanceledException>();
        platform.LastImage!.Disposed.Should().BeTrue();
        platform.Handles.Should().ContainSingle().Which.IsClosed.Should().BeTrue();
    }

    private sealed class ImageReadStats
    {
        internal int Reads;
        internal int BytesRead;
        internal bool Disposed;
    }

    private sealed class CountingImage(byte[] bytes, Action? onRead = null, int maximumRead = int.MaxValue) : MemoryStream(bytes, writable: false)
    {
        internal ImageReadStats Stats { get; } = new();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer[..Math.Min(buffer.Length, maximumRead)], cancellationToken);
            Stats.Reads++;
            Stats.BytesRead += read;
            onRead?.Invoke();
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            Stats.Disposed = true;
        }
    }

    private sealed class ListenerPlatform : ProcessProof.IPlatform
    {
        public string InstalledPath => @"C:\fake\ollama.exe";
        internal int ListenerPid = 4242;
        internal string Sid = "same";
        internal int Session = 1;
        internal string Path = @"C:\fake\ollama.exe";
        internal DateTimeOffset Started = DateTimeOffset.UnixEpoch;
        internal byte[] Image = [1, 2, 3];
        internal int MaximumRead = int.MaxValue;
        internal bool DenyImage;
        internal bool ReplaceDuringHash;
        internal bool ExitDuringHash;
        internal int ExecutableReads;
        internal ImageReadStats? LastImage;
        internal Action? OnRead;
        internal readonly List<SafeProcessHandle> Handles = [];

        public byte[] Listeners(uint family) => family switch
        {
            2 => WindowsOllamaToolTransportTests.Listener(ListenerPid, 0x0100007F),
            23 => [0, 0, 0, 0],
            _ => throw new NotSupportedException(),
        };

        public SafeProcessHandle OpenProcess(uint access, int pid)
        {
            // A same-user server may allow query-limited + synchronize but not VM reads or full access.
            if (access != 0x00101000 || pid != 4242) { throw new Win32Exception(5); }
            var handle = new SafeProcessHandle(pid, ownsHandle: false);
            Handles.Add(handle);
            return handle;
        }

        public string ImagePath(SafeProcessHandle process) => DenyImage ? throw new Win32Exception(5) : Path;
        public DateTimeOffset CreationTime(SafeProcessHandle process) => Started;
        public (string Sid, int Session) Owner(SafeProcessHandle process) => (Sid, Session);
        public (string? Sid, int Session) CurrentUser() => ("same", 1);
        public bool IsAlive(SafeProcessHandle process) => !process.IsClosed && (!ExitDuringHash || ExecutableReads == 0);
        public Stream OpenExecutable(string path)
        {
            path.Should().Be(InstalledPath);
            ExecutableReads++;
            if (ReplaceDuringHash) { ListenerPid = 4343; }
            var image = new CountingImage(Image, OnRead, MaximumRead);
            LastImage = image.Stats;
            return image;
        }
    }

    [Theory]
    [InlineData("current", true)]
    [InlineData("missing", false)]
    [InlineData("expired", false)]
    [InlineData("future", false)]
    [InlineData("revoked", false)]
    [InlineData("process-exited", false)]
    [InlineData("installation-unknown", false)]
    [InlineData("installation-missing", false)]
    [InlineData("replacement", false)]
    [InlineData("revoked-during-observation", false)]
    public async Task OnlyAFreshHostReceiptForTheSelectedInstalledModelCanAdvertiseOrResolveAProfile(string state, bool available)
    {
        using var f = new Fixture();
        if (state is "missing") { f.Value = null; }
        if (state is "expired") { f.Time.Now = f.Time.Now.AddMinutes(2); }
        if (state is "future") { f.Time.Now = f.Time.Now.AddMinutes(-2); }
        if (state is "revoked") { await f.Revoked.CancelAsync(); }
        if (state is "process-exited") { f.ProcessCurrent = false; }
        if (state is "installation-unknown") { f.Installation = LocalProviderInstallation.Unknown; }
        if (state is "installation-missing") { f.Installation = LocalProviderInstallation.Missing; }
        if (state is "replacement") { f.OnObserve = () => f.Value = null; }
        if (state is "revoked-during-observation") { f.OnObserve = f.Revoked.Cancel; }
        var observation = await f.Resolver.ObserveAsync(Token);
        observation.For(ProviderService.Local).Status.Should().Be(available ? ProviderCatalogueStatus.Current : ProviderCatalogueStatus.Unavailable);
        observation.Catalogues.Where(item => item.Service != ProviderService.Local).Should()
            .OnlyContain(item => item.Status == ProviderCatalogueStatus.Unavailable && item.Models.Count == 0);
        (await f.Resolver.ResolveAsync(f.Selection, f.Profile, Token)).Should().Be(available ? f.Value : null);
        if (state is "missing" or "expired" or "future" or "revoked" or "installation-unknown" or "installation-missing")
        { f.Observations.Should().Be(0); }
    }

    [Theory]
    [InlineData("account")]
    [InlineData("revision")]
    [InlineData("model")]
    [InlineData("reasoning")]
    [InlineData("context")]
    [InlineData("selection")]
    public async Task SelectionAndEveryTupleFieldAreExactRatherThanProviderSuppliedDefaults(string field)
    {
        using var f = new Fixture();
        var tuple = field switch
        {
            "account" => f.Profile with { Account = new("foreign") },
            "revision" => f.Profile with { CatalogueRevision = new(2) },
            "model" => f.Profile with { Model = new("hostile") },
            "reasoning" => f.Profile with { Reasoning = new("on") },
            "context" => f.Profile with { Context = new("unbounded") },
            _ => f.Profile,
        };
        var selection = field is "selection" ? f.Selection with { Model = new(Guid.NewGuid()) } : f.Selection;
        (await f.Resolver.ResolveAsync(selection, tuple, Token)).Should().BeNull();
    }

    [Fact]
    public async Task BindingIsFreshExactRevocableAndDoesNotSurviveAdmissionLoss()
    {
        using var f = new Fixture();
        var provenance = new ModelTurnProvenance(new(Guid.NewGuid()), HostRequest.Create(RequestOrigin.LocalUi), f.Selection);
        using var turn = new CancellationTokenSource();
        var admitted = true;
        var registered = await f.Resolver.ResolveAsync(f.Selection, f.Profile, Token);
        registered.Should().BeSameAs(f.Value);
        var binding = await f.Resolver.BindAsync(f.Value!, provenance, f.Profile, () => admitted, turn.Token);
        TestContext.Current.TestOutputHelper!.WriteLine("Registration and binding: source reads={0}, independent process checks={1}",
            f.SourceReads, f.Observations);
        binding.Should().NotBeNull();
        binding!.Provenance.Should().BeSameAs(provenance);
        binding.ProcessId.Should().Be(4242);
        binding.Model.Should().Be("deterministic-fake:one");
        binding.IsAdmitted().Should().BeTrue();
        admitted = false;
        binding.IsAdmitted().Should().BeFalse();
        (await f.Resolver.BindAsync(f.Value!, provenance, f.Profile, () => admitted, turn.Token)).Should().BeNull();
        admitted = true;
        await f.Revoked.CancelAsync();
        binding.IsAdmitted().Should().BeFalse();
        await turn.CancelAsync();
        binding.Revoked.IsCancellationRequested.Should().BeTrue();
    }

    [Fact]
    public async Task CancelledObservationDoesNotReturnACurrentCatalogue()
    {
        using var f = new Fixture();
        using var cancellation = new CancellationTokenSource();
        f.OnObserve = cancellation.Cancel;
        await f.Resolver.Invoking(value => value.ObserveAsync(cancellation.Token)).Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("pid")]
    [InlineData("path")]
    [InlineData("unc")]
    [InlineData("hash")]
    [InlineData("start")]
    public void InvalidRuntimeIdentitiesAreRejected(string field)
    {
        var action = () => new WindowsOllamaRuntimeIdentity(field is "pid" ? 0 : 4242,
            field is "start" ? DateTimeOffset.MinValue : DateTimeOffset.UtcNow,
            field is "path" ? "relative.exe" : field is "unc" ? @"\\host\share\ollama.exe" : @"C:\fake\ollama.exe",
            field is "hash" ? "unknown" : Digest);
        action.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("model-digest")]
    [InlineData("missing-digest")]
    [InlineData("revocation")]
    [InlineData("unimplemented-reasoning")]
    [InlineData("unimplemented-context")]
    [InlineData("managed-reasoning")]
    [InlineData("selectable-context")]
    [InlineData("process-after-evidence")]
    public void IncompleteOrUnimplementedReceiptCannotInventAnExecutableProfile(string field)
    {
        using var f = new Fixture();
        var original = f.Value!;
        var profile = f.Profile;
        var model = new ProviderCatalogueModel(profile.Model, "Deterministic fake", f.Selection,
            [new(new(field is "unimplemented-reasoning" ? "on" : "off"), "Reasoning", field is "managed-reasoning")],
            [new(new(field is "unimplemented-context" ? "unbounded" : "bounded"), "Context", field is not "selectable-context")],
            TestModelBindings.For(profile.Model.Value));
        var catalogue = new ProviderCapabilityCatalogue(ProviderService.Local, ProviderCatalogueStatus.Current,
            profile.Account, profile.CatalogueRevision, f.Time.Now, f.Time.Now.AddMinutes(1), [model]);
        var action = () => new WindowsOllamaModelReceipt(catalogue,
            field is "process-after-evidence"
                ? new(4242, f.Time.Now.AddSeconds(1), @"C:\fake\ollama.exe", Digest) : original.Runtime,
            original.RuntimeVersion, new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [field is "missing-digest" ? "other-model" : profile.Model.Value] = field is "model-digest" ? "unknown" : Digest,
            },
            field is "revocation" ? CancellationToken.None : f.Revoked.Token);
        action.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void IPv6ObservationMustBeKnownAndCannotHideAnAdditionalRuntimeListener()
    {
        WindowsOllamaToolProcessObservation.HasNoIpv6Listener([]).Should().BeFalse();
        WindowsOllamaToolProcessObservation.HasNoIpv6Listener([1, 0, 0, 0]).Should().BeFalse();
        WindowsOllamaToolProcessObservation.HasNoIpv6Listener([0, 0, 0, 0]).Should().BeTrue();
        var table = new byte[60];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(table, 1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(24), 11434);
        WindowsOllamaToolProcessObservation.HasNoIpv6Listener(table).Should().BeFalse();
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(table.AsSpan(24), 11435);
        WindowsOllamaToolProcessObservation.HasNoIpv6Listener(table).Should().BeTrue();
    }

    internal sealed class Fixture : IWindowsOllamaModelSource, ILocalProviderInstallationObservation, IDisposable
    {
        internal Clock Time { get; } = new();
        internal CancellationTokenSource Revoked { get; } = new();
        internal WindowsOllamaModelReceipt? Value;
        internal LocalProviderInstallation Installation = LocalProviderInstallation.Installed;
        internal bool ProcessCurrent = true;
        internal int SourceReads;
        internal int Observations;
        internal Action? OnObserve;
        internal ModelProviderSelection Selection { get; } = ModelProviderSelection.OllamaCandidate;
        internal ProviderProfileTuple Profile { get; } = new(ProviderService.Local, new("fake-host-account"), new(1),
            new("deterministic-fake:one"), new("off"), new("bounded"));
        internal WindowsOllamaRuntimeResolver Resolver { get; }
        internal Fixture()
        {
            var model = new ProviderCatalogueModel(Profile.Model, "Deterministic fake", Selection,
                [new(Profile.Reasoning, "Off", false)], [new(Profile.Context, "Host bounded", true)], TestModelBindings.For(Profile.Model.Value));
            var catalogue = new ProviderCapabilityCatalogue(ProviderService.Local, ProviderCatalogueStatus.Current,
                Profile.Account, Profile.CatalogueRevision, Time.Now, Time.Now.AddMinutes(1), [model]);
            Value = new(catalogue, new(4242, Time.Now, @"C:\fake\ollama.exe", Digest), "fake-runtime",
                new Dictionary<string, string>(StringComparer.Ordinal) { [Profile.Model.Value] = Digest }, Revoked.Token);
            Resolver = new(this, this, Time, NullLogger<WindowsOllamaRuntimeResolver>.Instance, (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                Observations++;
                OnObserve?.Invoke();
                return Task.FromResult(ProcessCurrent);
            });
        }
        public Task<WindowsOllamaModelReceipt?> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SourceReads++;
            return Task.FromResult(Value);
        }
        public Task<LocalProviderInstallation> ObserveAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Installation);
        }
        public void Dispose() => Revoked.Dispose();
    }
    internal sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = new(2026, 10, 23, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}